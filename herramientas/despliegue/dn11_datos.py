#!/usr/bin/env python3
"""Paso de DATOS de DN-11 (diseno/DIRECTRICES-NUEVAS.md): los siete parámetros `atraso.*` de las alertas de atraso. El
ensamblado 1.0.33.0 los lee; son filas y viajan acá, ANTES de subir ese ensamblado.

    python3 herramientas/despliegue/dn11_datos.py [--env=<archivo .env>] [--solo-verificar]
        [--correos=a@b.com,c@d.com] [--teams-chatid=19:...@thread.v2]

Idempotente. Los cinco de horas (`atraso.horas.*`) salen de `playbooks/datos/parametros.md`: si falta, se crea; si existe con
otro valor, se denuncia y NO se toca (se versiona con `herramientas/construir/parametro.py`).

`atraso.correos` y `atraso.teams.chatid` DIVERGEN POR AMBIENTE y el repositorio es PÚBLICO: el playbook lleva `[]` y un espacio en
blanco, y los valores reales se pasan por la línea de comandos, solo para el ambiente de `--env`, sin escribirse nunca en un
archivo del repositorio:
  - sin la opción: si el parámetro falta se crea con el valor del playbook (sin correos / sin chat); si ya existe se deja como
    está (nunca se pisa lo que cargó un ambiente);
  - con la opción: si falta se crea con ese valor; si existe con OTRO valor se agrega la versión siguiente con el valor nuevo y se
    desactiva la anterior (versionar es agregar una fila, nunca editar la vigente; DD-02: una sola versión activa).
`--correos` es una lista separada por comas; `--teams-chatid` es el Conversation ID del chat grupal (`19:...@thread.v2`).
Imprime la URL del ambiente antes de escribir y nunca imprime las direcciones ni el id.

Última línea: JSON con `estado` (actualizado | ya_existia | difiere | error) y `detalle`.
"""
import json
import os
import re
import sys

_AQUI = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, _AQUI)

from dn06_datos import ARCHIVO_ENV, TIPO_PARAMETRO, Dataverse, escribir, filas_del_playbook, todas  # noqa: E402

CORREOS = "atraso.correos"
CHAT = "atraso.teams.chatid"
HORAS = ["atraso.horas.porclasificar", "atraso.horas.sinfinalizar", "atraso.horas.sindigitar",
         "atraso.horas.sinaprobar", "atraso.horas.repetir"]
DIVERGENTES = [CORREOS, CHAT]

_CORREO = re.compile(r"^[^@\s,;]+@[^@\s,;]+\.[^@\s,;]+$")
_CHAT = re.compile(r"^19:\S+@thread\.\S+$")


def correos_a_json(texto):
    """`a@b.com,c@d.com` -> `["a@b.com","c@d.com"]`. Falla si alguna no parece una dirección."""
    lista = [c.strip() for c in texto.split(",") if c.strip()]
    if not lista:
        raise ValueError("--correos no trae ninguna dirección")
    malas = [c for c in lista if not _CORREO.match(c)]
    if malas:
        raise ValueError(f"--correos trae {len(malas)} valor(es) que no parecen una dirección de correo")
    return json.dumps(lista, ensure_ascii=False)


def validar_chat(texto):
    chat = texto.strip()
    if not _CHAT.match(chat):
        raise ValueError("--teams-chatid no parece un Conversation ID de Teams (19:...@thread.v2)")
    return chat


def _existentes(dv, nombre):
    return todas(dv, "sanic_mppp_tbl_parametros?$select=sanic_valor,sanic_version,statecode"
                     f"&$filter=sanic_nombre eq '{nombre}'")


def _crear(dv, fila, valor, version, solo_verificar, informe):
    cuerpo = {"sanic_nombre": fila["sanic_nombre"], "sanic_version": version, "sanic_valor": valor,
              "sanic_tipo": TIPO_PARAMETRO[fila["sanic_tipo"]["etiqueta"]], "sanic_descripcion": fila["sanic_descripcion"]}
    escribir(dv, "POST", "sanic_mppp_tbl_parametros", cuerpo, solo_verificar, informe, f"crea {fila['sanic_nombre']} v{version}")


def paso_horas(dv, fila, solo_verificar, informe):
    nombre = fila["sanic_nombre"]
    existentes = _existentes(dv, nombre)
    activas = [e for e in existentes if e.get("statecode") == 0]
    if activas:
        vigente = max(activas, key=lambda e: e["sanic_version"])
        if (vigente["sanic_valor"] or "").strip() != fila["sanic_valor"].strip():
            raise ValueError(f"el parámetro {nombre} ya existe con OTRO valor; no se toca (se versiona con parametro.py)")
        return 0
    # Existe pero está inactivo: la versión nueva es la siguiente a la más alta, nunca una que ya existe (la clave es nombre+versión).
    version = max(e["sanic_version"] for e in existentes) + 1 if existentes else fila["sanic_version"]
    _crear(dv, fila, fila["sanic_valor"], version, solo_verificar, informe)
    return 1


def paso_divergente(dv, fila, valor_nuevo, solo_verificar, informe):
    """`valor_nuevo` es None si no se pasó la opción de ese parámetro."""
    nombre = fila["sanic_nombre"]
    existentes = _existentes(dv, nombre)
    activas = [e for e in existentes if e.get("statecode") == 0]
    if not activas:
        version = max((e["sanic_version"] for e in existentes), default=0) + 1 if existentes else fila["sanic_version"]
        _crear(dv, fila, fila["sanic_valor"] if valor_nuevo is None else valor_nuevo, version, solo_verificar, informe)
        return 1
    if valor_nuevo is None:
        return 0  # ya cargado en este ambiente: nunca se pisa
    vigente = max(activas, key=lambda e: e["sanic_version"])
    if (vigente["sanic_valor"] or "").strip() == valor_nuevo.strip():
        return 0
    version = max(e["sanic_version"] for e in existentes) + 1
    _crear(dv, fila, valor_nuevo, version, solo_verificar, informe)
    for e in activas:
        escribir(dv, "PATCH", f"sanic_mppp_tbl_parametros({e['sanic_mppp_tbl_parametroid']})", {"statecode": 1, "statuscode": 2},
                 solo_verificar, informe, f"desactiva {nombre} v{e['sanic_version']}")
    return 1


def main(argv):
    solo_verificar = "--solo-verificar" in argv
    env = next((a.split("=", 1)[1] for a in argv if a.startswith("--env=")), ARCHIVO_ENV)
    correos = next((a.split("=", 1)[1] for a in argv if a.startswith("--correos=")), None)
    chat = next((a.split("=", 1)[1] for a in argv if a.startswith("--teams-chatid=")), None)
    conocidas = ("--solo-verificar", "--env=", "--correos=", "--teams-chatid=")
    desconocidas = [a.split("=", 1)[0] for a in argv if not a.startswith(conocidas)]
    if desconocidas:
        print(json.dumps({"estado": "error", "detalle": f"argumentos desconocidos: {desconocidas}"}, ensure_ascii=False))
        return 2
    informe = []
    try:
        correos_json = None if correos is None else correos_a_json(correos)
        chat_valor = None if chat is None else validar_chat(chat)
        playbook = {f["sanic_nombre"]: f for f in filas_del_playbook("playbooks/datos/parametros.md") if f["sanic_nombre"] in HORAS + DIVERGENTES}
        faltan = [n for n in HORAS + DIVERGENTES if n not in playbook]
        if faltan:
            raise ValueError(f"el playbook de parámetros no trae: {faltan}")
        dv = Dataverse(archivo_env=env)
        print(f"Ambiente: {dv.org}{' (solo verificar)' if solo_verificar else ''}")
        cambios = sum(paso_horas(dv, playbook[n], solo_verificar, informe) for n in HORAS)
        cambios += paso_divergente(dv, playbook[CORREOS], correos_json, solo_verificar, informe)
        cambios += paso_divergente(dv, playbook[CHAT], chat_valor, solo_verificar, informe)
    except Exception as e:  # noqa: BLE001 - se informa y se sale con error
        print("\n".join(informe))
        print(json.dumps({"estado": "error", "detalle": str(e)}, ensure_ascii=False))
        return 1
    print("\n".join(informe))
    estado = "ya_existia" if cambios == 0 else ("difiere" if solo_verificar else "actualizado")
    print(json.dumps({"estado": estado, "detalle": f"parámetros {cambios}"}, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
