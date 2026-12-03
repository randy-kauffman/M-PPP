# Playbook: vista · Filas - Esencial

Subgrilla "Filas" de la pestana Esencial de Solicitud (2026-12-03). Reemplaza ahi a "Active Filas", que habia quedado
filtrando solo la clasificacion BAC por error.

El `fetchxml` y el `layoutxml` NO se escriben aca: los genera la herramienta desde las columnas, el orden y el filtro.

## 1. Identidad

```json
{
  "tipo_playbook": "vista",
  "version_skill": "0.1.0",
  "proyecto": "2026-001-referencias-planes-pago",
  "inventario": "12.2",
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
  "tipo": "vista",
  "nombre": "Filas - Esencial",
  "tabla": "sanic_mppp_tbl_fila",
  "clase": "Publica",
  "descripcion": "Filas de una solicitud con las columnas de la plantilla de Excel y su estado. Subgrilla de la pestana Esencial.",
  "pordefecto": false,
  "columnas": [
    {
      "nombre": "sanic_gestion",
      "ancho": 100
    },
    {
      "nombre": "sanic_clasificacion",
      "ancho": 114
    },
    {
      "nombre": "sanic_numeroplan",
      "ancho": 131
    },
    {
      "nombre": "sanic_nombrebeneficiario",
      "ancho": 177
    },
    {
      "nombre": "sanic_tipoidentificacion",
      "ancho": 164
    },
    {
      "nombre": "sanic_numeroidentificacion",
      "ancho": 184
    },
    {
      "nombre": "sanic_referencia",
      "ancho": 200
    },
    {
      "nombre": "sanic_numerocuenta",
      "ancho": 143
    },
    {
      "nombre": "sanic_moneda",
      "ancho": 100
    },
    {
      "nombre": "sanic_banco",
      "ancho": 100
    },
    {
      "nombre": "sanic_estado",
      "ancho": 130
    }
  ],
  "orden": [],
  "filtro": {
    "tipo": "and",
    "condiciones": [
      {
        "columna": "statecode",
        "operador": "eq",
        "valores": [
          0
        ]
      }
    ]
  }
}
```
