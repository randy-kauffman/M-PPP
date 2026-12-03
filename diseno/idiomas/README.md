# Etiquetas en español (3082) — parche

Decisión del aprobador (2026-12-03): opción B. Solo se **agrega** la etiqueta 3082. El 1033 no se toca.

## Alcance

- Entra: nombres visibles de tablas, columnas, opciones, vistas, formularios, pestañas, secciones, celdas y la app.
- No entra: descripciones, `auditoria.html`, `comunicacion.html`, nombres técnicos (choices `CH -`, claves, Custom API, flujos, variables), mensajes de plugins ni datos.
- No entra: sitemap y comandos, que ya tienen 3082 (algunos textos sin tildes).

## Cantidades

| Tipo | Etiquetas | Con texto distinto al 1033 |
|---|---|---|
| columna | 313 | 223 |
| celda | 211 | 100 |
| vista | 112 | 89 |
| seccion | 97 | 63 |
| opcion-global | 84 | 11 |
| opcion | 54 | 51 |
| form-nombre | 39 | 33 |
| tabla | 24 | 8 |
| pestana | 16 | 0 |
| app | 1 | 0 |
| **Total** | **951** | **578** |

## Tablas afectadas

- `sanic_mppp_tbl_autorizacioncliente`
- `sanic_mppp_tbl_autorizacionplan`
- `sanic_mppp_tbl_autorizado`
- `sanic_mppp_tbl_bitacora`
- `sanic_mppp_tbl_cliente`
- `sanic_mppp_tbl_fila`
- `sanic_mppp_tbl_motivoaccion`
- `sanic_mppp_tbl_parametro`
- `sanic_mppp_tbl_plan`
- `sanic_mppp_tbl_regla`
- `sanic_mppp_tbl_resultadoregla`
- `sanic_mppp_tbl_solicitud`

## Cómo se aplica (tras la aprobación)

1. Piloto: solo las pestañas del formulario `Solicitud`. Se publica y se comprueba con un usuario en español en Dev.
2. Si el piloto muestra "Esencial" y "General", se aplica el resto. La herramienta agrega 3082 sin quitar el 1033 y es repetible.
3. Se relee desde un export: todo 1033 visible tiene su 3082 y ningún 1033 cambió.
4. Se agregan al parche solo los componentes tocados y se exporta.

## Traducciones que cambian

Fuente: [`es-3082.json`](es-3082.json). Todo texto que no figura se copia igual.

Las vistas "(estándar)" son las que trae la plataforma y conviven, activas, con una vista propia del mismo nombre.

| 1033 (actual) | 3082 (nuevo) |
|---|---|
| 1 Que recibimos | 1 Qué recibimos |
| 2 Que paso con la solicitud | 2 Qué pasó con la solicitud |
| 3 Que paso con cada registro | 3 Qué pasó con cada registro |
| 4 Que respondimos | 4 Qué respondimos |
| 5 Linea de tiempo | 5 Línea de tiempo |
| Accion | Acción |
| Active | Activo |
| Active Autorizaciones | Autorizaciones activas (estándar) |
| Active Autorizaciones por cliente | Autorizaciones por cliente activas (estándar) |
| Active Autorizados | Autorizados activos (estándar) |
| Active Bitácoras | Bitácoras activas |
| Active Clientes | Clientes activos (estándar) |
| Active Filas | Filas activas |
| Active Motivos de accion | Motivos de acción activos |
| Active Parámetros | Parámetros activos (estándar) |
| Active Planes | Planes activos (estándar) |
| Active Reglas | Reglas activas (estándar) |
| Active Resultados de reglas | Resultados de reglas activos |
| Active Solicitudes | Solicitudes activas |
| Auditoria | Auditoría |
| Autorizacion | Autorización |
| Autorizacion por cliente | Autorización por cliente |
| Autorizacion por cliente Advanced Find View | Vista de búsqueda avanzada de autorización por cliente |
| Autorizacion por cliente Associated View | Vista asociada de autorización por cliente |
| Autorizacion por cliente Lookup View | Vista de búsqueda de autorización por cliente |
| Autorización Advanced Find View | Vista de búsqueda avanzada de autorización |
| Autorización Associated View | Vista asociada de autorización |
| Autorización Lookup View | Vista de búsqueda de autorización |
| Autorizado Advanced Find View | Vista de búsqueda avanzada de autorizado |
| Autorizado Associated View | Vista asociada de autorizado |
| Autorizado Lookup View | Vista de búsqueda de autorizado |
| Banca en Linea | Banca en Línea |
| Bitacora | Bitácora |
| Bitacora - Auditoria | Bitácora - Auditoría |
| Bitacoras | Bitácoras |
| Bitácora Advanced Find View | Vista de búsqueda avanzada de bitácora |
| Bitácora Associated View | Vista asociada de bitácora |
| Bitácora Lookup View | Vista de búsqueda de bitácora |
| Bloqueo de cierre (tecnico) | Bloqueo de cierre (técnico) |
| Clasificacion | Clasificación |
| Cliente Advanced Find View | Vista de búsqueda avanzada de cliente |
| Cliente Associated View | Vista asociada de cliente |
| Cliente Lookup View | Vista de búsqueda de cliente |
| Codigo | Código |
| Codigo de la regla | Código de la regla |
| ColorStrip | Franja de color |
| Created By | Creado por |
| Created By (Delegate) | Creado por (delegado) |
| Created On | Fecha de creación |
| Definicion | Definición |
| Descripcion | Descripción |
| Details | Detalles |
| Envia a revision | Envía a revisión |
| Evidencia de la autorizacion | Evidencia de la autorización |
| Exclusion | Exclusión |
| Fila Advanced Find View | Vista de búsqueda avanzada de fila |
| Fila Associated View | Vista asociada de fila |
| Fila Lookup View | Vista de búsqueda de fila |
| Filas - Auditoria | Filas - Auditoría |
| Filas validas | Filas válidas |
| Footer | Pie de página |
| Gestion | Gestión |
| Header | Encabezado |
| Import Sequence Number | Número de secuencia de importación |
| Inactive | Inactivo |
| Inactive Autorizaciones | Autorizaciones inactivas |
| Inactive Autorizaciones por cliente | Autorizaciones por cliente inactivas |
| Inactive Autorizados | Autorizados inactivos |
| Inactive Bitácoras | Bitácoras inactivas |
| Inactive Clientes | Clientes inactivos |
| Inactive Filas | Filas inactivas |
| Inactive Motivos de accion | Motivos de acción inactivos |
| Inactive Parámetros | Parámetros inactivos |
| Inactive Planes | Planes inactivos |
| Inactive Reglas | Reglas inactivas |
| Inactive Resultados de reglas | Resultados de reglas inactivos |
| Inactive Solicitudes | Solicitudes inactivas |
| Inclusion | Inclusión |
| Information | Información |
| Modificacion | Modificación |
| Modified By | Modificado por |
| Modified By (Delegate) | Modificado por (delegado) |
| Modified On | Fecha de modificación |
| Motivo de accion | Motivo de acción |
| Motivo de accion Advanced Find View | Vista de búsqueda avanzada de motivo de acción |
| Motivo de accion Associated View | Vista asociada de motivo de acción |
| Motivo de accion Lookup View | Vista de búsqueda de motivo de acción |
| Motivo de clasificacion | Motivo de clasificación |
| Motivo de revision | Motivo de revisión |
| Motivos de accion | Motivos de acción |
| My Autorizaciones | Mis autorizaciones |
| My Autorizaciones por cliente | Mis autorizaciones por cliente |
| My Autorizados | Mis autorizados |
| My Bitácoras | Mis bitácoras |
| My Clientes | Mis clientes |
| My Filas | Mis filas |
| My Motivos de accion | Mis motivos de acción |
| My Parámetros | Mis parámetros |
| My Planes | Mis planes |
| My Reglas | Mis reglas |
| My Resultados de reglas | Mis resultados de reglas |
| My Solicitudes | Mis solicitudes |
| Numero | Número |
| Numero de cuenta | Número de cuenta |
| Numero de fila | Número de fila |
| Numero de identificacion | Número de identificación |
| Numero de plan | Número de plan |
| Owner | Propietario |
| Owning Business Unit | Unidad de negocio propietaria |
| Owning Team | Equipo propietario |
| Owning User | Usuario propietario |
| Para atencion manual | Para atención manual |
| Parametro | Parámetro |
| Parametros | Parámetros |
| Parametros activos | Parámetros activos |
| Parámetro Advanced Find View | Vista de búsqueda avanzada de parámetro |
| Parámetro Associated View | Vista asociada de parámetro |
| Parámetro Lookup View | Vista de búsqueda de parámetro |
| Plan Advanced Find View | Vista de búsqueda avanzada de plan |
| Plan Associated View | Vista asociada de plan |
| Plan Lookup View | Vista de búsqueda de plan |
| Que recibimos | Qué recibimos |
| Que se respondio | Qué se respondió |
| Quick Find Active Autorizaciones | Búsqueda rápida de autorizaciones activas |
| Quick Find Active Autorizaciones por cliente | Búsqueda rápida de autorizaciones por cliente activas |
| Quick Find Active Autorizados | Búsqueda rápida de autorizados activos |
| Quick Find Active Bitácoras | Búsqueda rápida de bitácoras activas |
| Quick Find Active Clientes | Búsqueda rápida de clientes activos |
| Quick Find Active Filas | Búsqueda rápida de filas activas |
| Quick Find Active Motivos de accion | Búsqueda rápida de motivos de acción activos |
| Quick Find Active Parámetros | Búsqueda rápida de parámetros activos |
| Quick Find Active Planes | Búsqueda rápida de planes activos |
| Quick Find Active Reglas | Búsqueda rápida de reglas activas |
| Quick Find Active Resultados de reglas | Búsqueda rápida de resultados de reglas activos |
| Quick Find Active Solicitudes | Búsqueda rápida de solicitudes activas |
| Quien actuo | Quién actuó |
| Razon | Razón |
| Razon social | Razón social |
| Rechazada en validacion | Rechazada en validación |
| Record Created On | Fecha de creación del registro |
| Regla Advanced Find View | Vista de búsqueda avanzada de regla |
| Regla Associated View | Vista asociada de regla |
| Regla Lookup View | Vista de búsqueda de regla |
| Reintentos de validacion | Reintentos de validación |
| Requiere atencion manual | Requiere atención manual |
| Requiere revision | Requiere revisión |
| Resultado de regla Advanced Find View | Vista de búsqueda avanzada de resultado de regla |
| Resultado de regla Associated View | Vista asociada de resultado de regla |
| Resultado de regla Lookup View | Vista de búsqueda de resultado de regla |
| Revision | Revisión |
| Revision atendida | Revisión atendida |
| Si | Sí |
| Sin autorizacion | Sin autorización |
| Solicitud Advanced Find View | Vista de búsqueda avanzada de solicitud |
| Solicitud Associated View | Vista asociada de solicitud |
| Solicitud Lookup View | Vista de búsqueda de solicitud |
| Solicitudes - Auditoria | Solicitudes - Auditoría |
| Status | Estado |
| Status Reason | Razón para el estado |
| Time Zone Rule Version Number | Número de versión de regla de zona horaria |
| Tipo de identificacion | Tipo de identificación |
| UTC Conversion Time Zone Code | Código de zona horaria de conversión UTC |
| Validacion terminada | Validación terminada |
| Version | Versión |
| Version de parametros | Versión de parámetros |
