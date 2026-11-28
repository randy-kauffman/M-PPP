using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using Sanic.Mppp.Plugins.Dominio;

namespace Sanic.Mppp.Plugins.Datos
{
    /// <summary>
    /// DN-11 (diseno/DIRECTRICES-NUEVAS.md): lo que hace falta leer para saber qué solicitudes están atrasadas. Contrato:
    ///  - número FIJO de consultas, nunca una por solicitud ni por fila: UNA de solicitudes (No reconocida, No es correo
    ///    nuevo, En proceso), UNA de filas abiertas (Validada o Digitada) de las En proceso y UNA del último evento
    ///    "Alerta de atraso" de la Bitácora de todas; las dos últimas se parten en tandas de <see cref="TamanoDeTanda"/> ids
    ///    (el `In` de Dataverse no admite listas enormes) y cada tanda repite exactamente las mismas consultas. Una consulta
    ///    vuelve a pedir su página siguiente solo si la plataforma dice que hay más (<see cref="RolesDeMppp.LeerTodo"/>);
    ///  - la fecha de la última alerta es la MÁS NUEVA de la Bitácora de esa solicitud; sin ninguna, nula;
    ///  - una solicitud sin filas abiertas sale con la lista vacía; sin solicitudes de esos estados no se consulta nada más;
    ///  - un valor que no se puede traducir (estado fuera del enum, nombre o fecha de recibido vacíos) es
    ///    <see cref="InvalidOperationException"/> que nombra tabla, columna y registro, como el resto de `Datos/`.
    /// </summary>
    public sealed class AtrasosDataverse
    {
        /// <summary>Ids por consulta `In`: bien por debajo del límite de parámetros de la base.</summary>
        public const int TamanoDeTanda = 500;

        private readonly IOrganizationService _servicio;

        public AtrasosDataverse(IOrganizationService servicio)
        {
            _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
        }

        public IReadOnlyList<SolicitudParaAtraso> Leer()
        {
            // Consulta 1: las solicitudes que PUEDEN alertar. Los demás estados nunca alertan (AlertasDeAtraso).
            var consulta = new QueryExpression(TablasHistorico.Solicitud) { ColumnSet = new ColumnSet("sanic_nombre", "sanic_estadoprocesamiento", "sanic_fecharecibido") };
            consulta.Criteria.AddCondition("sanic_estadoprocesamiento", ConditionOperator.In,
                (int)EstadoDeLaSolicitud.NoReconocida, (int)EstadoDeLaSolicitud.NoEsCorreoNuevo, (int)EstadoDeLaSolicitud.EnProceso);
            var solicitudes = RolesDeMppp.LeerTodo(_servicio, consulta)
                .Select(e => new SolicitudParaAtraso
                {
                    Id = e.Id,
                    Numero = Texto(e, "sanic_nombre"),
                    Estado = Choice<EstadoDeLaSolicitud>(e, "sanic_estadoprocesamiento"),
                    FechaRecibido = Fecha(e, "sanic_fecharecibido"),
                })
                .ToList();
            if (solicitudes.Count == 0) return solicitudes;

            var filasPorSolicitud = LeerFilasAbiertas(solicitudes.Where(s => s.Estado == EstadoDeLaSolicitud.EnProceso).Select(s => s.Id).ToList());
            var ultimaAlerta = LeerUltimasAlertas(solicitudes.Select(s => s.Id).ToList());
            foreach (var s in solicitudes)
            {
                s.Filas = filasPorSolicitud.TryGetValue(s.Id, out var filas) ? filas : new List<FilaParaAtraso>();
                s.UltimaAlerta = ultimaAlerta.TryGetValue(s.Id, out var fecha) ? fecha : (DateTime?)null;
            }

            return solicitudes;
        }

        // Consulta 2 (por tanda): las filas Validada o Digitada de esas solicitudes.
        private Dictionary<Guid, List<FilaParaAtraso>> LeerFilasAbiertas(IReadOnlyList<Guid> solicitudesEnProceso)
        {
            var resultado = new Dictionary<Guid, List<FilaParaAtraso>>();
            foreach (var tanda in EnTandas(solicitudesEnProceso))
            {
                var consulta = new QueryExpression(TablasHistorico.Fila)
                {
                    ColumnSet = new ColumnSet("sanic_solicitudid", "sanic_numerofila", "sanic_estado", "sanic_fechavalidada", "sanic_fechadigitada"),
                };
                consulta.Criteria.AddCondition("sanic_solicitudid", ConditionOperator.In, tanda.Cast<object>().ToArray());
                consulta.Criteria.AddCondition("sanic_estado", ConditionOperator.In, (int)EstadoDeLaFila.Validada, (int)EstadoDeLaFila.Digitada);
                foreach (var e in RolesDeMppp.LeerTodo(_servicio, consulta))
                {
                    var solicitud = e.GetAttributeValue<EntityReference>("sanic_solicitudid")?.Id ?? Guid.Empty;
                    if (!resultado.TryGetValue(solicitud, out var lista))
                    {
                        lista = new List<FilaParaAtraso>();
                        resultado[solicitud] = lista;
                    }

                    lista.Add(new FilaParaAtraso
                    {
                        Numero = e.GetAttributeValue<int>("sanic_numerofila"),
                        Estado = Choice<EstadoDeLaFila>(e, "sanic_estado"),
                        FechaValidada = FechaOpcional(e, "sanic_fechavalidada"),
                        FechaDigitada = FechaOpcional(e, "sanic_fechadigitada"),
                    });
                }
            }

            return resultado;
        }

        // Consulta 3 (por tanda): los eventos "Alerta de atraso" de esas solicitudes; se queda con el más nuevo de cada una.
        private Dictionary<Guid, DateTime> LeerUltimasAlertas(IReadOnlyList<Guid> solicitudes)
        {
            var resultado = new Dictionary<Guid, DateTime>();
            foreach (var tanda in EnTandas(solicitudes))
            {
                var consulta = new QueryExpression(TablasHistorico.Bitacora) { ColumnSet = new ColumnSet("sanic_solicitudid", "sanic_fechaevento") };
                consulta.Criteria.AddCondition("sanic_solicitudid", ConditionOperator.In, tanda.Cast<object>().ToArray());
                consulta.Criteria.AddCondition("sanic_evento", ConditionOperator.Equal, (int)EventoDeBitacora.AlertaDeAtraso);
                foreach (var e in RolesDeMppp.LeerTodo(_servicio, consulta))
                {
                    var solicitud = e.GetAttributeValue<EntityReference>("sanic_solicitudid")?.Id ?? Guid.Empty;
                    var fecha = FechaOpcional(e, "sanic_fechaevento");
                    if (fecha.HasValue && (!resultado.TryGetValue(solicitud, out var actual) || fecha.Value > actual))
                    {
                        resultado[solicitud] = fecha.Value;
                    }
                }
            }

            return resultado;
        }

        private static IEnumerable<List<Guid>> EnTandas(IReadOnlyList<Guid> ids)
        {
            for (var i = 0; i < ids.Count; i += TamanoDeTanda)
            {
                yield return ids.Skip(i).Take(TamanoDeTanda).ToList();
            }
        }

        private static InvalidOperationException ErrorColumna(Entity registro, string columna) =>
            new InvalidOperationException($"La tabla '{registro.LogicalName}' tiene el registro {registro.Id} con la columna '{columna}' vacía o con un valor que no se puede traducir.");

        private static string Texto(Entity e, string columna)
        {
            if (e.Contains(columna) && e[columna] is string valor && valor.Length > 0) return valor;
            throw ErrorColumna(e, columna);
        }

        private static DateTime Fecha(Entity e, string columna) =>
            FechaOpcional(e, columna) ?? throw ErrorColumna(e, columna);

        // Dataverse devuelve las fechas en UTC; el código nunca las convierte (mismo criterio que SolicitudesDataverse).
        private static DateTime? FechaOpcional(Entity e, string columna) =>
            e.Contains(columna) && e[columna] is DateTime valor ? DateTime.SpecifyKind(valor, DateTimeKind.Utc) : (DateTime?)null;

        private static TEnum Choice<TEnum>(Entity e, string columna) where TEnum : struct, Enum
        {
            if (e.Contains(columna) && e[columna] is OptionSetValue opcion && Enum.IsDefined(typeof(TEnum), opcion.Value)) return (TEnum)(object)opcion.Value;
            throw ErrorColumna(e, columna);
        }
    }
}
