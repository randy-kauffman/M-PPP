using System;
using System.Collections.Generic;
using System.Linq;

namespace Sanic.Mppp.Plugins.Dominio
{
    /// <summary>DN-11: las cuatro situaciones de atraso que alertan.</summary>
    public enum SituacionDeAtraso
    {
        /// <summary>Solicitud en No reconocida o No es correo nuevo, medida desde que llegó el correo.</summary>
        PorClasificar = 1,
        /// <summary>Solicitud En proceso con alguna fila abierta (Validada o Digitada), medida desde que llegó el correo.</summary>
        SinFinalizar = 2,
        /// <summary>Filas en Validada, medidas desde su `sanic_fechavalidada`.</summary>
        SinDigitar = 3,
        /// <summary>Filas en Digitada, medidas desde su `sanic_fechadigitada`.</summary>
        SinAprobar = 4,
    }

    /// <summary>Los umbrales de `atraso.horas.*` (DN-11). Un umbral en 0 (o negativo) apaga esa situación.</summary>
    public sealed class UmbralesDeAtraso
    {
        public int HorasPorClasificar { get; set; }
        public int HorasSinFinalizar { get; set; }
        public int HorasSinDigitar { get; set; }
        public int HorasSinAprobar { get; set; }

        /// <summary>Cada cuánto se repite la alerta de la misma solicitud mientras siga atrasada. 0 = en cada corrida.</summary>
        public int HorasRepetir { get; set; }
    }

    public sealed class FilaParaAtraso
    {
        public int Numero { get; set; }
        public EstadoDeLaFila Estado { get; set; }
        public DateTime? FechaValidada { get; set; }
        public DateTime? FechaDigitada { get; set; }
    }

    public sealed class SolicitudParaAtraso
    {
        public Guid Id { get; set; }
        public string Numero { get; set; }
        public EstadoDeLaSolicitud Estado { get; set; }
        public DateTime FechaRecibido { get; set; }

        /// <summary>Fecha del último evento "Alerta de atraso" de su Bitácora, o nulo si nunca alertó.</summary>
        public DateTime? UltimaAlerta { get; set; }

        public IReadOnlyList<FilaParaAtraso> Filas { get; set; } = new FilaParaAtraso[0];
    }

    /// <summary>Una situación atrasada de una solicitud: cuántas filas (0 si es de la solicitud) y hace cuántas horas enteras
    /// (la fila más vieja, si son filas).</summary>
    public sealed class SituacionAtrasada
    {
        public SituacionAtrasada(SituacionDeAtraso situacion, int filas, int horas)
        {
            Situacion = situacion;
            Filas = filas;
            Horas = horas;
        }

        public SituacionDeAtraso Situacion { get; }
        public int Filas { get; }
        public int Horas { get; }
    }

    public sealed class AtrasoDeSolicitud
    {
        public Guid SolicitudId { get; set; }
        public string Numero { get; set; }

        /// <summary>En el orden de <see cref="SituacionDeAtraso"/>.</summary>
        public IReadOnlyList<SituacionAtrasada> Situaciones { get; set; }

        /// <summary>El texto para el aviso, la Bitácora y el resumen: ver <see cref="AlertasDeAtraso.Detalle"/>.</summary>
        public string Detalle { get; set; }
    }

    /// <summary>
    /// DN-11 (diseno/DIRECTRICES-NUEVAS.md): qué solicitudes están atrasadas en esta corrida. Función pura: no lee reloj ni
    /// Dataverse. FIRMA DEL ARQUITECTO; contrato fijado por <c>Dn11Aceptacion</c>:
    ///  - solo alertan las solicitudes **No reconocida / No es correo nuevo** (situación PorClasificar) y **En proceso** (las
    ///    otras tres); cualquier otro estado, nunca;
    ///  - una situación cuenta si pasaron **al menos** sus horas (horas corridas: `ahora - desde >= umbral`); umbral &lt;= 0 la apaga;
    ///    una fila sin su fecha de estado no cuenta;
    ///  - si la solicitud alertó hace menos de `HorasRepetir`, no se incluye (aunque siga atrasada);
    ///  - una solicitud atrasada por varias situaciones sale UNA vez, con todas;
    ///  - las horas son enteras, redondeadas hacia abajo; el resultado sale en el orden en que llegaron las solicitudes.
    /// </summary>
    public static class AlertasDeAtraso
    {
        public static IReadOnlyList<AtrasoDeSolicitud> Evaluar(IEnumerable<SolicitudParaAtraso> solicitudes, UmbralesDeAtraso umbrales, DateTime ahoraUtc)
        {
            var resultado = new List<AtrasoDeSolicitud>();
            foreach (var s in solicitudes)
            {
                // Repetición: si alertó hace menos de HorasRepetir, esta corrida no la incluye.
                if (s.UltimaAlerta.HasValue && umbrales.HorasRepetir > 0
                    && (ahoraUtc - s.UltimaAlerta.Value).TotalHours < umbrales.HorasRepetir)
                    continue;

                var situaciones = new List<SituacionAtrasada>();
                switch (s.Estado)
                {
                    case EstadoDeLaSolicitud.NoReconocida:
                    case EstadoDeLaSolicitud.NoEsCorreoNuevo:
                        Agregar(situaciones, SituacionDeAtraso.PorClasificar, 0, s.FechaRecibido, umbrales.HorasPorClasificar, ahoraUtc);
                        break;
                    case EstadoDeLaSolicitud.EnProceso:
                        var abierta = false;
                        var sinDigitar = new List<DateTime>();
                        var sinAprobar = new List<DateTime>();
                        foreach (var f in s.Filas ?? new FilaParaAtraso[0])
                        {
                            if (f.Estado == EstadoDeLaFila.Validada)
                            {
                                abierta = true;
                                if (f.FechaValidada.HasValue && Cumple(f.FechaValidada.Value, umbrales.HorasSinDigitar, ahoraUtc))
                                    sinDigitar.Add(f.FechaValidada.Value);
                            }
                            else if (f.Estado == EstadoDeLaFila.Digitada)
                            {
                                abierta = true;
                                if (f.FechaDigitada.HasValue && Cumple(f.FechaDigitada.Value, umbrales.HorasSinAprobar, ahoraUtc))
                                    sinAprobar.Add(f.FechaDigitada.Value);
                            }
                        }
                        if (abierta)
                            Agregar(situaciones, SituacionDeAtraso.SinFinalizar, 0, s.FechaRecibido, umbrales.HorasSinFinalizar, ahoraUtc);
                        if (sinDigitar.Count > 0)
                            situaciones.Add(new SituacionAtrasada(SituacionDeAtraso.SinDigitar, sinDigitar.Count, HorasEnteras(sinDigitar.Min(), ahoraUtc)));
                        if (sinAprobar.Count > 0)
                            situaciones.Add(new SituacionAtrasada(SituacionDeAtraso.SinAprobar, sinAprobar.Count, HorasEnteras(sinAprobar.Min(), ahoraUtc)));
                        break;
                    default:
                        continue;
                }

                if (situaciones.Count == 0) continue;
                resultado.Add(new AtrasoDeSolicitud
                {
                    SolicitudId = s.Id,
                    Numero = s.Numero,
                    Situaciones = situaciones,
                    Detalle = Detalle(situaciones),
                });
            }
            return resultado;
        }

        // Horas corridas: cuenta si pasaron al menos las horas del umbral; umbral <= 0 apaga la situación.
        private static bool Cumple(DateTime desde, int umbral, DateTime ahoraUtc) =>
            umbral > 0 && (ahoraUtc - desde).TotalHours >= umbral;

        private static int HorasEnteras(DateTime desde, DateTime ahoraUtc) => (int)Math.Floor((ahoraUtc - desde).TotalHours);

        private static void Agregar(List<SituacionAtrasada> lista, SituacionDeAtraso situacion, int filas, DateTime desde, int umbral, DateTime ahoraUtc)
        {
            if (Cumple(desde, umbral, ahoraUtc))
                lista.Add(new SituacionAtrasada(situacion, filas, HorasEnteras(desde, ahoraUtc)));
        }

        /// <summary>
        /// El texto de las situaciones, unidas por "; " y con punto final. Exactos:
        ///  - PorClasificar: "Por clasificar sin atender desde hace {h} h"
        ///  - SinFinalizar: "Sin finalizar, recibida hace {h} h"
        ///  - SinDigitar: "{n} fila(s) sin digitar, la más vieja desde hace {h} h" ("1 fila sin digitar desde hace {h} h" si es una)
        ///  - SinAprobar: igual con "sin aprobar".
        /// </summary>
        public static string Detalle(IReadOnlyList<SituacionAtrasada> situaciones)
        {
            var partes = new List<string>();
            foreach (var x in situaciones)
            {
                switch (x.Situacion)
                {
                    case SituacionDeAtraso.PorClasificar:
                        partes.Add("Por clasificar sin atender desde hace " + x.Horas + " h");
                        break;
                    case SituacionDeAtraso.SinFinalizar:
                        partes.Add("Sin finalizar, recibida hace " + x.Horas + " h");
                        break;
                    case SituacionDeAtraso.SinDigitar:
                        partes.Add(Filas(x, "sin digitar"));
                        break;
                    case SituacionDeAtraso.SinAprobar:
                        partes.Add(Filas(x, "sin aprobar"));
                        break;
                }
            }
            return string.Join("; ", partes) + ".";
        }

        private static string Filas(SituacionAtrasada x, string que) =>
            x.Filas == 1
                ? "1 fila " + que + " desde hace " + x.Horas + " h"
                : x.Filas + " filas " + que + ", la más vieja desde hace " + x.Horas + " h";
    }
}
