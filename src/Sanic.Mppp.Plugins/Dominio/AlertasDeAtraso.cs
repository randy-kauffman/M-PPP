using System;
using System.Collections.Generic;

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
            throw new NotImplementedException();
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
            throw new NotImplementedException();
        }
    }
}
