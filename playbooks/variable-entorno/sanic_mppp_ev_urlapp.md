# Playbook: variable-entorno · sanic_mppp_ev_urlapp

Addendum DN-11 (enlaces, 2026-11-28). `AlertarAtrasos` la lee para poner enlaces a la solicitud y a la app en el correo y en Teams.

URL base de la app model-driven `sanic_mppp_mda_mantenimientoppp` en ESTE entorno, con `?appid=<appmoduleid>`. **Sin valor
no hay enlaces** (el cuerpo queda como siempre): por eso es `obligatoria: false` y la definicion trae el valor por
defecto vacio. El `appmoduleid` es de cada entorno; hay que consultarlo en cada uno
(`appmodules?$filter=uniquename eq 'sanic_mppp_mda_mantenimientoppp'`).

## 1. Identidad

```json
{
  "tipo_playbook": "variable-entorno",
  "version_skill": "0.1.0",
  "proyecto": "2026-001-referencias-planes-pago",
  "fase": 1,
  "entorno_url": "https://org36e60d9d.crm.dynamics.com/",
  "solucion": "sanic_mppp_sol_mantenimientoppp",
  "publisher": "Sistemas_Abiertos_Nicaragua",
  "prefijo": "sanic",
  "abrev": "mppp",
  "prefijo_opciones": 15946,
  "lcid": 1033,
  "inventario": "10.3"
}
```

## 2. Qué se crea

```json
{
  "tipo": "variable-entorno",
  "nombre": "sanic_mppp_ev_urlapp",
  "displayname": "EV - MPPP - URL de la app",
  "descripcion": "URL base de la app MPPP (con ?appid=) para los enlaces de las alertas de atraso. Vacia = sin enlaces.",
  "tipovalor": "Texto",
  "obligatoria": false,
  "valor": "https://org36e60d9d.crm.dynamics.com/main.aspx?appid=7221de0a-9db6-f111-aaad-000d3a350099"
}
```

## 3. Precondiciones

- La definicion viaja en la solucion (sin valor por defecto); el VALOR no, porque es de este entorno: al importar el parche en otro ambiente se carga ahi (`variable_entorno.py` con el playbook del ambiente, o a mano en Power Apps) con su propio `appmoduleid`. Hasta entonces las alertas salen sin enlaces.
