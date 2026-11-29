# Playbook: custom-api · sanic_mppp_capi_alertaratrasos

DN-11 (`diseno/DIRECTRICES-NUEVAS.md`, "Alertas de atraso dentro y fuera de la app"), aprobada el 2026-11-28.

Precondición: el paquete `sanic_mppp_pkg_plugins` tiene que estar registrado
(`playbooks/paquete-plugins/sanic_mppp_pkg_plugins.md`) con
`Sanic.Mppp.Plugins.Api.AlertarAtrasosApi` entre sus `tipos` (ensamblado 1.0.34.0 o posterior): esta API apunta a un
`plugintype` que solo existe después de subir el paquete.

**Qué hace.** La llama solo `MPPP-VIG`, con la cuenta de servicio, una vez por corrida. Lee los parámetros `atraso.*`,
busca las solicitudes atrasadas con un número fijo de consultas y, por cada una que toque alertar: deja un evento
"Alerta de atraso" en la Bitácora (valor 159460022 de `sanic_mppp_ch_eventobitacora`, origen Custom API, fila 0, sin actor,
con el detalle de qué falta) y crea un aviso dentro de la app (`appnotification`) para cada Ejecutivo y Supervisor
habilitado, directo o por equipo (`RolesDeMppp`, DN-08). Devuelve el resumen para el correo y para el chat de Teams.
Sin nada nuevo que alertar devuelve `cantidad` 0, todo vacío, y no escribe nada. Contrato completo en el XML doc de
`Sanic.Mppp.Plugins.Api.AlertarAtrasos` y `AlertarAtrasosApi`.

**Quién la puede llamar.** Mismo control que `sanic_mppp_capi_clasificarcorreo` y `sanic_mppp_capi_validarsolicitud`, las otras
APIs que llama un flujo: `ExecutePrivilegeName` = `prvCreatesanic_mppp_tbl_solicitud`, que tiene la cuenta de servicio de los
flujos. El plugin corre con SYSTEM (`CreateOrganizationService(null)`) porque lee roles y crea avisos para otros usuarios.
No es una API de personas ni del RPA.

**Sin entradas.** Todo lo que necesita sale de los parámetros (`playbooks/datos/parametros.md`):
`atraso.horas.porclasificar|sinfinalizar|sindigitar|sinaprobar|repetir` (Número; falta uno = error de configuración que lo nombra),
`atraso.correos` (JSON, lista de direcciones; ausente = vacía) y `atraso.teams.chatid` (Texto; en blanco = no se publica en Teams).

## 1. Identidad

```json
{
  "tipo_playbook": "custom-api",
  "version_skill": "0.1.0",
  "proyecto": "2026-001-referencias-planes-pago",
  "inventario": "DN-11",
  "fase": 1,
  "entorno_url": "https://org36e60d9d.crm.dynamics.com/",
  "solucion": "sanic_mppp_sol_mantenimientoppp",
  "publisher": "Sistemas_Abiertos_Nicaragua",
  "prefijo": "sanic",
  "abrev": "mppp",
  "prefijo_opciones": 15946,
  "lcid": 1033
}
```

## 2. Qué se crea

```json
{
  "tipo": "custom-api",
  "nombre": "sanic_mppp_capi_alertaratrasos",
  "displayname": "CAPI - MPPP - Alertar atrasos",
  "descripcion": "Busca las solicitudes atrasadas, deja el evento Alerta de atraso en la Bitacora, avisa dentro de la app a Ejecutivos y Supervisores y devuelve el resumen para el correo y el chat de Teams.",
  "plugintype": "Sanic.Mppp.Plugins.Api.AlertarAtrasosApi",
  "esfuncion": false,
  "esprivada": false,
  "binding": "Global",
  "pasosdeterceros": "None",
  "habilitadaenflujos": false,
  "privilegio": "prvCreatesanic_mppp_tbl_solicitud",
  "entrada": [],
  "salida": [
    {
      "nombre": "asunto",
      "displayname": "CAPI_OP - MPPP - Asunto",
      "descripcion": "Asunto del correo. Vacio si no hay nada que alertar.",
      "tipo": "String"
    },
    {
      "nombre": "cuerpohtml",
      "displayname": "CAPI_OP - MPPP - Cuerpo HTML",
      "descripcion": "Tabla HTML Solicitud, Recibida y Que falta, escapada. Cuerpo del correo y de Teams.",
      "tipo": "String"
    },
    {
      "nombre": "destinatarios",
      "displayname": "CAPI_OP - MPPP - Destinatarios",
      "descripcion": "Correos de Ejecutivos, Supervisores y atraso.correos, con punto y coma, sin repetidos.",
      "tipo": "String"
    },
    {
      "nombre": "teamschatid",
      "displayname": "CAPI_OP - MPPP - Teams chat id",
      "descripcion": "El valor de atraso.teams.chatid. Vacio si no esta cargado.",
      "tipo": "String"
    },
    {
      "nombre": "cantidad",
      "displayname": "CAPI_OP - MPPP - Cantidad",
      "descripcion": "Cuantas solicitudes se alertaron en esta corrida. 0: no se manda nada.",
      "tipo": "Integer"
    }
  ]
}
```

## 3. Precondiciones

- El paquete de plugins registrado, con `Sanic.Mppp.Plugins.Api.AlertarAtrasosApi` entre sus `plugintype` (ensamblado 1.0.34.0 o posterior).
- El privilegio `prvCreatesanic_mppp_tbl_solicitud` existe (lo crea la tabla Solicitud, ya construida). D-9.
- La opción 159460022 "Alerta de atraso" en `sanic_mppp_ch_eventobitacora` (`playbooks/choice-global/sanic_mppp_ch_eventobitacora.md`).
- Los siete parámetros `atraso.*` cargados (`herramientas/despliegue/dn11_datos.py`). Sin los cinco de horas la API responde con un error de configuración.

## 4. Qué es inmutable

`uniquename`, `binding`, `esfuncion`, `pasosdeterceros`, `habilitadaenflujos`; y de cada parámetro,
`nombre`, `tipo` y `opcional`. Un error en cualquiera de esos obliga a borrar la API entera y rehacerla.

## Addendum 2026-11-28: enlaces

- Lee la variable de entorno `sanic_mppp_ev_urlapp` (valor del entorno; si no hay, el valor por defecto; vacía, ausente o no http/https = sin enlaces y `cuerpohtml` idéntico al de antes).
- Con ella, en `cuerpohtml` el número de solicitud es `<a href="{base}&pagetype=entityrecord&etn=sanic_mppp_tbl_solicitud&id={id}">{numero}</a>` (con `?` si la base no lo trae; atributos escapados) y al final va `<p><a href="{base}">Abrir MPPP</a></p>`. Teams usa el mismo cuerpo.
- El aviso en la app (solo el de atraso) lleva en `data` la acción "Abrir solicitud" con URL relativa `?pagetype=entityrecord&etn=sanic_mppp_tbl_solicitud&id={id}`. Sin cambios en parámetros de entrada ni salidas.
- Requiere ensamblado 1.0.34.0.
