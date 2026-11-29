using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization.Json;
using System.Text;
using Microsoft.Xrm.Sdk;
using Sanic.Mppp.Plugins.Datos;
using Sanic.Mppp.Plugins.Dominio;

namespace Sanic.Mppp.Plugins.Api
{
    /// <summary>Lo que la Custom API le devuelve al flujo MPPP-VIG. Sin nada que alertar: <see cref="Cantidad"/> 0 y todo vacío.</summary>
    public sealed class ResultadoDeAlertas
    {
        public static readonly ResultadoDeAlertas Vacio = new ResultadoDeAlertas { Asunto = string.Empty, CuerpoHtml = string.Empty, Destinatarios = string.Empty, TeamsChatId = string.Empty };

        public string Asunto { get; set; }
        public string CuerpoHtml { get; set; }

        /// <summary>Direcciones separadas por punto y coma, sin repetidos (sin distinguir mayúsculas).</summary>
        public string Destinatarios { get; set; }

        public string TeamsChatId { get; set; }
        public int Cantidad { get; set; }
    }

    /// <summary>
    /// DN-11 (diseno/DIRECTRICES-NUEVAS.md): la lógica de `sanic_mppp_capi_alertaratrasos`. El envoltorio `IPlugin` es
    /// <see cref="AlertarAtrasosApi"/>. Contrato:
    ///  - lee los parámetros ANTES de tocar nada: `atraso.horas.*` (Número, obligatorios: ausente o no entero >= 0 es
    ///    <see cref="InvalidPluginExecutionException"/> que nombra el parámetro), `atraso.correos` (JSON, lista de textos; ausente
    ///    = vacía) y `atraso.teams.chatid` (Texto; ausente o en blanco = vacío);
    ///  - busca lo atrasado con un número fijo de consultas (<see cref="AtrasosDataverse"/>) y decide con
    ///    <see cref="AlertasDeAtraso.Evaluar"/>;
    ///  - por cada solicitud atrasada: UN evento "Alerta de atraso" en la Bitácora (origen Custom API, fila 0, sin actor, con el
    ///    detalle) y UN aviso dentro de la app a cada Ejecutivo o Supervisor habilitado (directo o por equipo);
    ///  - alerta como mucho <see cref="MaximoPorCorrida"/> solicitudes por corrida, las más viejas; el resto sale en las siguientes;
    ///  - un aviso que falla se traza (sin datos) y se sigue: no aborta la corrida ni los demás avisos;
    ///  - sin nada que alertar NO escribe nada y devuelve <see cref="ResultadoDeAlertas.Vacio"/>;
    ///  - el correo es UN resumen por corrida: tabla Solicitud | Recibida | Qué falta, todo escapado, fechas en
    ///    `respuesta.zonahoraria` (por defecto -06:00, como el acuse). Destinatarios: los correos de esos usuarios más los fijos.
    /// </summary>
    public sealed class AlertarAtrasos
    {
        public const string ParametroHorasPorClasificar = "atraso.horas.porclasificar";
        public const string ParametroHorasSinFinalizar = "atraso.horas.sinfinalizar";
        public const string ParametroHorasSinDigitar = "atraso.horas.sindigitar";
        public const string ParametroHorasSinAprobar = "atraso.horas.sinaprobar";
        public const string ParametroHorasRepetir = "atraso.horas.repetir";
        public const string ParametroCorreos = "atraso.correos";
        public const string ParametroTeamsChatId = "atraso.teams.chatid";

        /// <summary>Addendum DN-11 (enlaces): `schemaname` de la variable de entorno con la URL base de la app (con `?appid=`).</summary>
        public const string VariableUrlApp = "sanic_mppp_ev_urlapp";

        private const string TablaSolicitud = "sanic_mppp_tbl_solicitud";

        /// <summary>
        /// Tope de solicitudes que alertan por corrida: las 50 más viejas por `sanic_fecharecibido`. Motivo: cada solicitud cuesta un
        /// evento de Bitácora y un `Create` por destinatario dentro de la ventana síncrona de 2 minutos del plugin (con 10 destinatarios,
        /// 50 solicitudes son 550 escrituras), y el resumen tiene que caber en un correo y en un mensaje de Teams (~28 KB). Las que
        /// quedan afuera no dejaron evento de Bitácora, así que la corrida siguiente (10 minutos después) las vuelve a encontrar sin
        /// esperar las horas de repetición.
        /// </summary>
        public const int MaximoPorCorrida = 50;

        private readonly AtrasosDataverse _atrasos;
        private readonly SolicitudesDataverse _solicitudes;
        private readonly CatalogosDataverse _catalogos;
        private readonly AvisosDataverse _avisos;
        private readonly Action<string> _trazar;

        /// <param name="trazar">Dónde dejar rastro de un aviso que falló (el trace del plugin); nulo = no se traza. Nunca recibe datos.</param>
        public AlertarAtrasos(AtrasosDataverse atrasos, SolicitudesDataverse solicitudes, CatalogosDataverse catalogos, AvisosDataverse avisos, Action<string> trazar = null)
        {
            _trazar = trazar ?? (_ => { });
            _atrasos = atrasos ?? throw new ArgumentNullException(nameof(atrasos));
            _solicitudes = solicitudes ?? throw new ArgumentNullException(nameof(solicitudes));
            _catalogos = catalogos ?? throw new ArgumentNullException(nameof(catalogos));
            _avisos = avisos ?? throw new ArgumentNullException(nameof(avisos));
        }

        public ResultadoDeAlertas Ejecutar(DateTime ahoraUtc)
        {
            // La configuración primero: una configuración rota se ve aunque hoy no haya nada atrasado.
            var umbrales = new UmbralesDeAtraso
            {
                HorasPorClasificar = Horas(ParametroHorasPorClasificar),
                HorasSinFinalizar = Horas(ParametroHorasSinFinalizar),
                HorasSinDigitar = Horas(ParametroHorasSinDigitar),
                HorasSinAprobar = Horas(ParametroHorasSinAprobar),
                HorasRepetir = Horas(ParametroHorasRepetir),
            };
            var correosFijos = LeerCorreosFijos();
            var chatId = LeerTexto(ParametroTeamsChatId);
            var desfase = LeerDesfase();

            var solicitudes = _atrasos.Leer();
            var evaluadas = AlertasDeAtraso.Evaluar(solicitudes, umbrales, ahoraUtc);
            if (evaluadas.Count == 0)
            {
                return ResultadoDeAlertas.Vacio;
            }

            // Tope por corrida: las más viejas primero (OrderBy es estable: a igual fecha, el orden en que llegaron).
            var recibidas = solicitudes.ToDictionary(s => s.Id, s => s.FechaRecibido);
            var atrasadas = evaluadas.OrderBy(a => recibidas[a.SolicitudId]).Take(MaximoPorCorrida).ToList();

            // Primero se arma TODO lo que no escribe (destinatarios, títulos y el resumen): si algo falla acá, no queda nada a medias.
            var destinatarios = _avisos.DestinatariosDeAtraso();
            var urlApp = BaseDeLaApp(_catalogos.VariableDeEntorno(VariableUrlApp));
            var resultado = new ResultadoDeAlertas
            {
                Cantidad = atrasadas.Count,
                Asunto = "MPPP: " + atrasadas.Count.ToString(CultureInfo.InvariantCulture) + " solicitud(es) atrasada(s)",
                CuerpoHtml = ArmarCuerpo(atrasadas, recibidas, desfase, urlApp),
                Destinatarios = UnirDestinatarios(destinatarios.Select(d => d.Correo), correosFijos),
                TeamsChatId = chatId,
            };

            // Después se escribe: por solicitud, el evento de Bitácora y luego los avisos. Un aviso que falla no tumba la corrida.
            foreach (var atraso in atrasadas)
            {
                _solicitudes.RegistrarEvento(atraso.SolicitudId, ahoraUtc, EventoDeBitacora.AlertaDeAtraso, OrigenDelEvento.CustomAPI, 0, null, atraso.Detalle);
                var titulo = "Solicitud " + atraso.Numero + " atrasada";
                foreach (var destinatario in destinatarios)
                {
                    try
                    {
                        _avisos.AvisarAtraso(destinatario.UsuarioId, titulo, atraso.Detalle, atraso.SolicitudId);
                    }
                    catch (Exception ex)
                    {
                        // Sin datos en el trace: ni usuario, ni solicitud, ni el mensaje de la excepción (puede traerlos).
                        _trazar("AlertarAtrasos: no se pudo crear un aviso dentro de la app (" + ex.GetType().Name + "); se sigue con los demás.");
                    }
                }
            }

            return resultado;
        }

        // ------------------------------------------------------------------ parámetros

        private int Horas(string nombre)
        {
            ParametroLeido parametro;
            try
            {
                parametro = _catalogos.Parametro(nombre);
            }
            catch (InvalidOperationException)
            {
                parametro = null; // valor vacío: el lector lo rechaza; para quien llama es lo mismo que faltar.
            }

            if (parametro == null || !int.TryParse(parametro.Valor.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var horas) || horas < 0)
            {
                throw new InvalidPluginExecutionException($"Falta el parámetro '{nombre}' o no es un número entero de horas (0 o más). Cargalo con herramientas/despliegue/dn11_datos.py.");
            }

            return horas;
        }

        /// <summary>Texto opcional: ausente, vacío o en blanco → "".</summary>
        private string LeerTexto(string nombre)
        {
            try
            {
                return _catalogos.Parametro(nombre)?.Valor?.Trim() ?? string.Empty;
            }
            catch (InvalidOperationException)
            {
                return string.Empty; // columna vacía: el lector la rechaza; para este parámetro vacío es válido.
            }
        }

        /// <summary>`atraso.correos`: lista JSON de textos (`["a@x.com","b@y.com"]`). Ausente → vacía; mal formada → error que nombra el parámetro.</summary>
        private IReadOnlyList<string> LeerCorreosFijos()
        {
            var texto = LeerTexto(ParametroCorreos);
            if (texto.Length == 0)
            {
                return new string[0];
            }

            try
            {
                using (var flujo = new MemoryStream(Encoding.UTF8.GetBytes(texto)))
                {
                    var lista = (string[])new DataContractJsonSerializer(typeof(string[])).ReadObject(flujo);
                    return (lista ?? new string[0]).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).ToList();
                }
            }
            catch (Exception ex) when (!(ex is InvalidPluginExecutionException))
            {
                throw new InvalidPluginExecutionException($"El parámetro '{ParametroCorreos}' no es una lista JSON de direcciones, por ejemplo [\"a@empresa.com\",\"b@empresa.com\"].");
            }
        }

        private TimeSpan LeerDesfase()
        {
            try
            {
                var parametro = _catalogos.Parametro(ValidarSolicitud.ParametroZonaHoraria);
                return parametro == null ? ValidarSolicitud.DesfaseDeZonaHorariaPorDefecto : ValidarSolicitud.DesfaseDeZonaHoraria(parametro.Valor);
            }
            catch (InvalidOperationException)
            {
                throw new InvalidPluginExecutionException($"El parámetro '{ValidarSolicitud.ParametroZonaHoraria}' está vacío o mal cargado: el formato es '+HH:mm' o '-HH:mm', por ejemplo '-06:00'.");
            }
        }

        // ------------------------------------------------------------------ resumen

        private static string UnirDestinatarios(IEnumerable<string> deUsuarios, IEnumerable<string> fijos)
        {
            var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var resultado = new List<string>();
            foreach (var correo in deUsuarios.Concat(fijos))
            {
                var limpio = correo?.Trim();
                if (!string.IsNullOrEmpty(limpio) && vistos.Add(limpio))
                {
                    resultado.Add(limpio);
                }
            }

            return string.Join(";", resultado);
        }

        /// <summary>La tabla del correo y del chat. Todo lo que viene de datos pasa por <see cref="WebUtility.HtmlEncode"/>.</summary>
        private static string ArmarCuerpo(IReadOnlyList<AtrasoDeSolicitud> atrasadas, IDictionary<Guid, DateTime> recibidas, TimeSpan desfase, string urlApp)
        {
            var sb = new StringBuilder();
            sb.Append("<p>Estas solicitudes llevan demasiado tiempo sin atenderse o sin terminarse:</p>");
            sb.Append("<table border=\"1\" cellpadding=\"6\" cellspacing=\"0\" style=\"border-collapse:collapse\">");
            sb.Append("<tr><th align=\"left\">Solicitud</th><th align=\"left\">Recibida</th><th align=\"left\">Qué falta</th></tr>");
            foreach (var atraso in atrasadas)
            {
                var recibida = recibidas.TryGetValue(atraso.SolicitudId, out var fecha)
                    ? (fecha + desfase).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)
                    : string.Empty;
                sb.Append("<tr><td>").Append(CeldaDeSolicitud(atraso, urlApp))
                  .Append("</td><td>").Append(WebUtility.HtmlEncode(recibida))
                  .Append("</td><td>").Append(WebUtility.HtmlEncode(atraso.Detalle))
                  .Append("</td></tr>");
            }

            sb.Append("</table>");
            if (urlApp.Length > 0)
            {
                sb.Append("<p><a href=\"").Append(WebUtility.HtmlEncode(urlApp)).Append("\">Abrir MPPP</a></p>");
            }

            return sb.ToString();
        }

        /// <summary>El número de la solicitud, escapado; con la URL de la app es un enlace que abre esa solicitud.</summary>
        private static string CeldaDeSolicitud(AtrasoDeSolicitud atraso, string urlApp)
        {
            var numero = WebUtility.HtmlEncode(atraso.Numero);
            if (urlApp.Length == 0)
            {
                return numero;
            }

            var separador = urlApp.IndexOf('?') >= 0 ? "&" : "?";
            var url = urlApp + separador + "pagetype=entityrecord&etn=" + TablaSolicitud + "&id=" + atraso.SolicitudId.ToString("D", CultureInfo.InvariantCulture);
            return "<a href=\"" + WebUtility.HtmlEncode(url) + "\">" + numero + "</a>";
        }

        /// <summary>La URL base si es absoluta http/https (nunca `javascript:` ni nada raro); si no, "" (sin enlaces).</summary>
        private static string BaseDeLaApp(string valor)
        {
            var texto = valor?.Trim() ?? string.Empty;
            return Uri.TryCreate(texto, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
                ? texto
                : string.Empty;
        }
    }
}
