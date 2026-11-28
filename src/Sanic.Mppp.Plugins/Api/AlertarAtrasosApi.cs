using System;
using Microsoft.Xrm.Sdk;
using Sanic.Mppp.Plugins.Datos;

namespace Sanic.Mppp.Plugins.Api
{
    /// <summary>
    /// El envoltorio `IPlugin` de `sanic_mppp_capi_alertaratrasos` (DN-11): traduce parámetros y arma las piezas. NO tiene
    /// lógica de negocio: eso es <see cref="AlertarAtrasos"/>. Contrato:
    ///  - SIN parámetros de entrada: lo llama solo MPPP-VIG, con la cuenta de servicio (la protege el privilegio de la API);
    ///  - salidas (String salvo `cantidad`, Integer), siempre las cinco con estos nombres exactos: `asunto`, `cuerpohtml`,
    ///    `destinatarios` (separados por punto y coma), `teamschatid` y `cantidad`;
    ///  - el servicio es SYSTEM (`CreateOrganizationService(null)`): lee los roles de los usuarios y crea avisos para ellos, cosas
    ///    que la cuenta de servicio no puede (mismo motivo que ClasificarCorreoApi);
    ///  - la fecha sale de `OperationCreatedOn` como UTC; el código nunca lee el reloj;
    ///  - deja rastro en el trace al empezar y al terminar (cuántas alertó), sin volcar correos ni detalles;
    ///  - una <see cref="InvalidPluginExecutionException"/> de adentro (configuración rota) se propaga con su mensaje; cualquier
    ///    otra excepción se traza completa y se vuelve a lanzar con un mensaje genérico.
    /// </summary>
    public sealed class AlertarAtrasosApi : IPlugin
    {
        public const string SalidaAsunto = "asunto";
        public const string SalidaCuerpoHtml = "cuerpohtml";
        public const string SalidaDestinatarios = "destinatarios";
        public const string SalidaTeamsChatId = "teamschatid";
        public const string SalidaCantidad = "cantidad";

        /// <summary>Lo único que se le dice a quien llama cuando algo se rompe de verdad. El detalle va al trace.</summary>
        public const string MensajeDeErrorGenerico = "No se pudieron calcular las alertas de atraso. El equipo tecnico ya tiene el detalle.";

        public void Execute(IServiceProvider serviceProvider)
        {
            if (serviceProvider == null)
            {
                throw new InvalidPluginExecutionException("No se recibió el proveedor de servicios del plugin.");
            }

            var contexto = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            var fabrica = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            var trace = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            if (contexto == null || fabrica == null || trace == null)
            {
                throw new InvalidPluginExecutionException("Faltan servicios de la plataforma para ejecutar la Custom API.");
            }

            try
            {
                trace.Trace("AlertarAtrasos: empieza.");

                var servicio = fabrica.CreateOrganizationService(null);
                var alertar = new AlertarAtrasos(
                    new AtrasosDataverse(servicio), new SolicitudesDataverse(servicio), new CatalogosDataverse(servicio), new AvisosDataverse(servicio), linea => trace.Trace(linea));

                var ahoraUtc = DateTime.SpecifyKind(contexto.OperationCreatedOn, DateTimeKind.Utc);
                var resultado = alertar.Ejecutar(ahoraUtc);

                contexto.OutputParameters[SalidaAsunto] = resultado.Asunto;
                contexto.OutputParameters[SalidaCuerpoHtml] = resultado.CuerpoHtml;
                contexto.OutputParameters[SalidaDestinatarios] = resultado.Destinatarios;
                contexto.OutputParameters[SalidaTeamsChatId] = resultado.TeamsChatId;
                contexto.OutputParameters[SalidaCantidad] = resultado.Cantidad;

                trace.Trace($"AlertarAtrasos: termina. cantidad={resultado.Cantidad}.");
            }
            catch (InvalidPluginExecutionException)
            {
                throw;
            }
            catch (Exception ex)
            {
                trace.Trace(ex.ToString());
                throw new InvalidPluginExecutionException(MensajeDeErrorGenerico);
            }
        }
    }
}
