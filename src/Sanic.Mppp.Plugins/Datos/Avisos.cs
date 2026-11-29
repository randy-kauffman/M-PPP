using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using Sanic.Mppp.Plugins.Api;

namespace Sanic.Mppp.Plugins.Datos
{
    /// <summary>Tablas nativas que toca la capa de datos para los avisos dentro de la app (diseno/05 DA-08).</summary>
    public static class TablasNativas
    {
        public const string Notificacion = "appnotification";
        public const string Usuario = "systemuser";
        public const string Rol = "role";
        public const string UsuarioRol = "systemuserroles";

        /// <summary>DN-08: intersect entity usuario ↔ equipo (`systemuserid`, `teamid`, los dos `Guid` crudos).</summary>
        public const string MiembroDeEquipo = "teammembership";

        /// <summary>DN-08: intersect entity equipo ↔ rol (`teamid`, `roleid`, los dos `Guid` crudos).</summary>
        public const string RolDeEquipo = "teamroles";

        // Los nombres de los roles, tal como se LLAMAN en el entorno (columna `name` de la tabla
        // `role`), que es por donde el plugin los busca. No es el nombre del archivo del playbook.
        //
        // Hasta el 2026-09-23 estas constantes decían `sr_mppp_ejecutivo`, tomado del nombre de
        // `playbooks/rol/sr_mppp_ejecutivo.md`. Ese valor no existe en ninguna columna de
        // Dataverse: el rol se llama `SR - MPPP - Ejecutivo`. La consulta devolvía cero filas
        // SIEMPRE, `DeterminarRoles` caía en `RolDeActor.Ninguno` y **ninguna transición de Fila
        // se podía autorizar, para nadie**. Las 793 pruebas pasaban porque el doble sembraba el
        // mismo string equivocado. Un identificador con el que se le habla al entorno se verifica
        // CONTRA EL ENTORNO (`herramientas/pruebas/verificar_roles.py`), no contra una constante.

        /// <summary>El rol de Ejecutivo (playbooks/rol/sr_mppp_ejecutivo.md; diseno/04 §2).</summary>
        public const string RolEjecutivo = "SR - MPPP - Ejecutivo";

        /// <summary>El rol de Supervisor (playbooks/rol/sr_mppp_supervisor.md; diseno/04 §2).</summary>
        public const string RolSupervisor = "SR - MPPP - Supervisor";

        /// <summary>
        /// D-44: el usuario de aplicación del RPA tiene su propio rol, distinto del de la cuenta de
        /// servicio de los flujos. Es de FASE 2 y todavía NO existe en el entorno: hasta que se cree
        /// con este nombre, ninguna transición del RPA es posible, que es lo correcto en fase 1.
        /// </summary>
        public const string RolRpa = "SR - MPPP - RPA";

        /// <summary>`title` de `appnotification`: 256 caracteres (Microsoft Learn, tabla `appnotification`).</summary>
        public const int LargoTitulo = 256;

        /// <summary>
        /// `body` de `appnotification`: 500 caracteres (Microsoft Learn, tabla `appnotification`). Revisión de código,
        /// 2026-09-21: acá decía 2000, así que un cuerpo largo no se recortaba y el `Create` habría fallado en Dataverse.
        /// </summary>
        public const int LargoCuerpo = 500;
    }

    /// <summary>DN-11: un usuario habilitado con rol de Ejecutivo o de Supervisor: a quién avisar y a qué correo escribirle.</summary>
    public sealed class DestinatarioDeAtraso
    {
        public DestinatarioDeAtraso(Guid usuarioId, string correo)
        {
            UsuarioId = usuarioId;
            Correo = correo;
        }

        public Guid UsuarioId { get; }

        /// <summary>`internalemailaddress`; nulo o vacío si el usuario no tiene.</summary>
        public string Correo { get; }
    }

    /// <summary>
    /// Avisos dentro de la app sobre la tabla nativa `appnotification` (diseno/05 DA-08: "a todos los ejecutivos, cuando un
    /// correo va a Por clasificar"). Contrato (lo fijan las pruebas `AvisosDataverseAceptacion`):
    ///  - los destinatarios son los usuarios HABILITADOS (`isdisabled` = false) que tienen el rol
    ///    <see cref="TablasNativas.RolEjecutivo"/>, resueltos con un número FIJO de consultas (a lo sumo tres: el rol, sus
    ///    usuarios, y los usuarios habilitados), nunca una por usuario;
    ///  - un `Create` de `appnotification` por destinatario, con `title`, `body` (recortados) y `ownerid` = ese usuario;
    ///  - sin destinatarios (no existe el rol, nadie lo tiene, o todos están deshabilitados) NO se crea nada y NO se lanza:
    ///    que nadie tenga el rol no puede tumbar la clasificación de un correo;
    ///  - un usuario repetido (el rol asignado dos veces, o por dos caminos) recibe UN solo aviso;
    ///  - título o cuerpo vacíos, o solicitud vacía: <see cref="ArgumentException"/> antes de tocar el servicio.
    /// El aviso de atraso (solo ese) lleva en `data` la acción "Abrir solicitud" (<see cref="DatosAbrirSolicitud"/>); los demás
    /// avisos nombran la solicitud en el título y en el cuerpo.
    /// </summary>
    public sealed class AvisosDataverse : IAvisos
    {
        private const string ColumnaIdRol = "roleid";
        private const string ColumnaIdUsuario = "systemuserid";

        private readonly IOrganizationService _servicio;

        public AvisosDataverse(IOrganizationService servicio)
        {
            _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
        }

        public void AvisarAEjecutivos(Guid solicitudId, string titulo, string cuerpo)
        {
            ValidarArgumentos(solicitudId, titulo, cuerpo);
            AvisarATodosConElRol(TablasNativas.RolEjecutivo, titulo, cuerpo);
        }

        /// <summary>D-64: "Tenés filas por aprobar", a todos los supervisores habilitados. Mismo contrato que
        /// <see cref="AvisarAEjecutivos"/> (mismo número fijo de consultas, mismo criterio de "sin destinatarios no se
        /// crea nada y no se lanza"), solo cambia el rol.</summary>
        public void AvisarFilasPorAprobar(Guid solicitudId, string titulo, string cuerpo)
        {
            ValidarArgumentos(solicitudId, titulo, cuerpo);
            AvisarATodosConElRol(TablasNativas.RolSupervisor, titulo, cuerpo);
        }

        /// <summary>
        /// D-64: "Tenés filas por digitar", al ejecutivo DUEÑO del cliente (RF-19, D-23) — no a todos los ejecutivos.
        /// Quien llama YA sabe qué cliente es (lo tiene en memoria del catálogo de planes: ninguna consulta extra por
        /// esto). Dos consultas fijas: el `ownerid` del Cliente, y si ese dueño está habilitado hoy. Sin dueño, con
        /// dueño que no es un usuario (un equipo: `appnotification` no admite notificar a un equipo, Microsoft Learn),
        /// o con el dueño deshabilitado: no se crea nada y no se lanza (mismo criterio que <see cref="AvisarAEjecutivos"/>:
        /// un dato de configuración incompleto no puede tumbar la validación de la solicitud).
        /// </summary>
        public void AvisarFilasPorDigitar(Guid solicitudId, Guid clienteId, string titulo, string cuerpo)
        {
            ValidarArgumentos(solicitudId, titulo, cuerpo);
            if (clienteId == Guid.Empty)
            {
                throw new ArgumentException("El id del cliente no puede estar vacío.", nameof(clienteId));
            }

            // Consulta 1: el dueño del Cliente.
            var cliente = _servicio.Retrieve(Tablas.Cliente, clienteId, new ColumnSet("ownerid"));
            var dueno = cliente.GetAttributeValue<EntityReference>("ownerid");
            if (dueno == null || !string.Equals(dueno.LogicalName, TablasNativas.Usuario, StringComparison.Ordinal))
            {
                return;
            }

            // Consulta 2: si ese dueño está habilitado hoy.
            var usuario = _servicio.Retrieve(TablasNativas.Usuario, dueno.Id, new ColumnSet("isdisabled"));
            if (usuario.GetAttributeValue<bool>("isdisabled"))
            {
                return;
            }

            Crear(dueno.Id, titulo, cuerpo);
        }

        private static void ValidarArgumentos(Guid solicitudId, string titulo, string cuerpo)
        {
            if (solicitudId == Guid.Empty)
            {
                throw new ArgumentException("El id de la solicitud no puede estar vacío.", nameof(solicitudId));
            }

            if (string.IsNullOrWhiteSpace(titulo))
            {
                throw new ArgumentException("El título del aviso no puede estar vacío.", nameof(titulo));
            }

            if (string.IsNullOrWhiteSpace(cuerpo))
            {
                throw new ArgumentException("El cuerpo del aviso no puede estar vacío.", nameof(cuerpo));
            }
        }

        /// <summary>Lo común a <see cref="AvisarAEjecutivos"/> y <see cref="AvisarFilasPorAprobar"/>: todos los usuarios
        /// HABILITADOS con ese rol (por `name`), asignado directo o heredado por un equipo (DN-08), con un número FIJO de
        /// consultas (a lo sumo cinco: rol, asignaciones directas, equipos con el rol, miembros de esos equipos, habilitados).</summary>
        private void AvisarATodosConElRol(string nombreDelRol, string titulo, string cuerpo)
        {
            // Un Create por destinatario (DA-08: "una por solicitud y por tanda, nunca una por fila" — acá la
            // "tanda" es el correo sin procesar, o la solicitud validada, y cada destinatario recibe la suya).
            foreach (var usuario in UsuariosHabilitadosConRol(new[] { nombreDelRol }, new ColumnSet(false)))
            {
                Crear(usuario.Id, titulo, cuerpo);
            }
        }

        /// <summary>
        /// DN-11: los usuarios HABILITADOS con rol de Ejecutivo o de Supervisor (directo o por equipo, sin repetidos), con su
        /// correo (`internalemailaddress`, nulo si no tiene). Mismo número fijo de consultas que
        /// <see cref="AvisarATodosConElRol"/> (los dos nombres de rol van en la MISMA consulta de roles). Nadie con esos roles →
        /// lista vacía, sin lanzar (no tener destinatarios no puede tumbar la alerta).
        /// </summary>
        public IReadOnlyList<DestinatarioDeAtraso> DestinatariosDeAtraso()
        {
            return UsuariosHabilitadosConRol(new[] { TablasNativas.RolEjecutivo, TablasNativas.RolSupervisor }, new ColumnSet("internalemailaddress"))
                .Select(u => new DestinatarioDeAtraso(u.Id, u.GetAttributeValue<string>("internalemailaddress")))
                .ToList();
        }

        /// <summary>DN-11: UN aviso dentro de la app a ese usuario (mismos recortes que los demás avisos). Con
        /// `solicitudId` lleva la acción "Abrir solicitud" en `data`; sin él (vacío) no lleva `data`.</summary>
        public void AvisarAtraso(Guid usuarioId, string titulo, string cuerpo, Guid solicitudId = default(Guid))
        {
            if (usuarioId == Guid.Empty)
            {
                throw new ArgumentException("El id del usuario no puede estar vacío.", nameof(usuarioId));
            }

            if (string.IsNullOrWhiteSpace(titulo))
            {
                throw new ArgumentException("El título del aviso no puede estar vacío.", nameof(titulo));
            }

            if (string.IsNullOrWhiteSpace(cuerpo))
            {
                throw new ArgumentException("El cuerpo del aviso no puede estar vacío.", nameof(cuerpo));
            }

            Crear(usuarioId, titulo, cuerpo, solicitudId == Guid.Empty ? null : DatosAbrirSolicitud(solicitudId));
        }

        /// <summary>
        /// Addendum DN-11: el JSON de `data` con la acción "Abrir solicitud" (Microsoft Learn, "Send in-app notifications within
        /// model-driven apps": `actions[].title` y `actions[].data` con `type` "url", `url` y `navigationTarget`). La URL es
        /// RELATIVA y empieza con `?` (formato admitido): abre la solicitud dentro de la misma app, sin variable de entorno.
        /// </summary>
        public static string DatosAbrirSolicitud(Guid solicitudId)
        {
            return "{\"actions\":[{\"title\":\"" + TituloAccionAbrir + "\",\"data\":{\"type\":\"url\",\"url\":\"?pagetype=entityrecord&etn=sanic_mppp_tbl_solicitud&id="
                + solicitudId.ToString("D", System.Globalization.CultureInfo.InvariantCulture) + "\",\"navigationTarget\":\"inline\"}}]}";
        }

        public const string TituloAccionAbrir = "Abrir solicitud";

        private IEnumerable<Entity> UsuariosHabilitadosConRol(IReadOnlyCollection<string> nombresDeRol, ColumnSet columnas)
        {
            // Consulta 1: los roles. Si no existe ninguno, nadie tiene que enterarse (DA-08): que nadie tenga el rol
            // no puede tumbar la clasificación de un correo ni la validación de una solicitud.
            var roles = RolesDeMppp.IdsPorNombre(_servicio, nombresDeRol);
            if (roles.Count == 0)
            {
                return new Entity[0];
            }

            // Consultas 2 a 4: quiénes tienen esos roles, directo o por equipo (sin repetidos). Las tres tablas son
            // intersect entities (columnas `Guid` crudas, D-59): `RolesDeMppp` ya lo resuelve.
            var usuariosConRol = RolesDeMppp.UsuariosConElRol(_servicio, roles.Keys.ToList()).ToList();
            if (usuariosConRol.Count == 0)
            {
                return new Entity[0];
            }

            // Consulta 5: de esos, quiénes están habilitados hoy.
            var consultaUsuarios = new QueryExpression(TablasNativas.Usuario) { ColumnSet = columnas };
            consultaUsuarios.Criteria.AddCondition(ColumnaIdUsuario, ConditionOperator.In, usuariosConRol.Cast<object>().ToArray());
            consultaUsuarios.Criteria.AddCondition("isdisabled", ConditionOperator.Equal, false);
            return _servicio.RetrieveMultiple(consultaUsuarios).Entities.ToList();
        }

        private void Crear(Guid usuarioId, string titulo, string cuerpo, string datos = null)
        {
            var aviso = new Entity(TablasNativas.Notificacion)
            {
                ["title"] = Recortar(titulo, TablasNativas.LargoTitulo),
                ["body"] = Recortar(cuerpo, TablasNativas.LargoCuerpo),
                ["ownerid"] = new EntityReference(TablasNativas.Usuario, usuarioId),
            };
            if (datos != null)
            {
                aviso["data"] = datos;
            }

            _servicio.Create(aviso);
        }

        /// <summary>Recorta sin partir un par subrogado (un carácter Unicode fuera del plano básico ocupa dos `char`).</summary>
        private static string Recortar(string texto, int largoMaximo)
        {
            if (texto.Length <= largoMaximo)
            {
                return texto;
            }

            var corte = largoMaximo;
            if (char.IsHighSurrogate(texto[corte - 1]))
            {
                corte--;
            }

            return texto.Substring(0, corte);
        }
    }
}
