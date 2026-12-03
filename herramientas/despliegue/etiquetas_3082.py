#!/usr/bin/env python3
"""Agrega la etiqueta 3082 a todo nombre visible, a través de la solución parche.

    python3 herramientas/despliegue/etiquetas_3082.py

1. Lee la solución principal y mete en el parche los componentes con nombres visibles.
2. Exporta el parche, agrega las etiquetas 3082 al customizations.xml, sube la
   versión e importa. La principal nunca se reimporta.
3. Publica y vuelve a exportar parche y principal para comprobar el resultado.

Solo AGREGA 3082: ningún 1033 cambia y un 3082 existente no se pisa. Repetible.
Traducciones: `diseno/idiomas/es-3082.json` (lo que no figura se copia igual).
"""
import base64
import io
import json
import os
import sys
import uuid
import zipfile
from xml.dom import minidom

_AQUI = os.path.dirname(os.path.abspath(__file__))
_RAIZ = os.path.normpath(os.path.join(_AQUI, "..", ".."))
sys.path.insert(0, os.path.dirname(_AQUI))
sys.path.insert(0, os.path.join(_AQUI, "..", "construir"))

PRINCIPAL = "sanic_mppp_sol_mantenimientoppp"
PARCHE = "sanic_mppp_sol_parche_1_3_1"
VERSION = "1.3.1.10"
TRADUCCIONES = os.path.join(_RAIZ, "diseno", "idiomas", "es-3082.json")
PREFIJO = "sanic_"

# contenedor -> (padres que son nombres visibles; None = cualquiera)
_CONTENEDORES = {
    "LocalizedNames": {"entity", "savedquery", "systemform", "AppModule"},
    "LocalizedCollectionNames": {"entity"},
    "displaynames": {"attribute"},
    "labels": {"tab", "section", "cell", "option", "state", "status"},
}


def _hijos(nodo):
    return [h for h in nodo.childNodes if h.nodeType == h.ELEMENT_NODE]


def _contenedores(doc):
    for nodo in doc.getElementsByTagName("*"):
        padres = _CONTENEDORES.get(nodo.tagName)
        if not padres or nodo.parentNode.nodeName not in padres:
            continue
        por_idioma = {h.getAttribute("languagecode"): h for h in _hijos(nodo)}
        base = por_idioma.get("1033")
        if base is not None and base.getAttribute("description"):
            yield nodo, base, por_idioma.get("3082")


def etiquetas_visibles(xml):
    """`[(texto_1033, texto_3082 | None)]` en orden de documento."""
    return [(base.getAttribute("description"), es.getAttribute("description") if es is not None else None)
            for _, base, es in _contenedores(minidom.parseString(xml))]


def agregar_3082(xml, traducciones):
    """Devuelve `(xml, cuántas_agregó)`."""
    doc = minidom.parseString(xml)
    agregadas = 0
    for nodo, base, es in list(_contenedores(doc)):
        if es is not None:
            continue
        nueva = base.cloneNode(True)
        texto = base.getAttribute("description")
        nueva.setAttribute("description", traducciones.get(texto, texto))
        nueva.setAttribute("languagecode", "3082")
        nodo.insertBefore(nueva, base.nextSibling)
        agregadas += 1
    if not agregadas:
        return xml, 0
    return doc.toxml(), agregadas


# ---------------------------------------------------------------- entorno ---

def _pedir(dv, metodo, ruta, cuerpo=None, timeout=900):
    estado, resp, _ = dv.call(metodo, ruta, cuerpo, timeout=timeout)
    if estado >= 300:
        raise SystemExit(f"{metodo} {ruta}: HTTP {estado} {str(resp)[:500]}")
    return resp


def _exportar(dv, solucion):
    resp = _pedir(dv, "POST", "ExportSolution", {"SolutionName": solucion, "Managed": False})
    return base64.b64decode(resp["ExportSolutionFile"])


def _leer(zbytes, nombre):
    return zipfile.ZipFile(io.BytesIO(zbytes)).read(nombre).decode("utf-8-sig")


def componentes(dv, xml_principal):
    """`[(tipo, id, descripción)]` de todo lo que tiene un nombre visible."""
    doc = minidom.parseString(xml_principal)
    lista = []
    for ent in doc.getElementsByTagName("Entity"):
        tabla = ent.getElementsByTagName("Name")[0].firstChild.data
        if not tabla.startswith(PREFIJO):
            continue
        meta = _pedir(dv, "GET", f"EntityDefinitions(LogicalName='{tabla}')?$select=MetadataId"
                                 "&$expand=Attributes($select=LogicalName,MetadataId)")
        ids = {a["LogicalName"]: a["MetadataId"] for a in meta["Attributes"]}
        lista.append((1, meta["MetadataId"], tabla))
        for a in ent.getElementsByTagName("attribute"):
            if a.getElementsByTagName("displaynames"):
                nombre = a.getAttribute("PhysicalName").lower()
                lista.append((2, ids[nombre], f"{tabla}.{nombre}"))
        for tipo, marca in ((26, "savedqueryid"), (60, "formid")):
            for n in ent.getElementsByTagName(marca):
                lista.append((tipo, n.firstChild.data.strip("{}"), f"{tabla} {marca}"))
    for raiz in doc.getElementsByTagName("optionsets"):
        if raiz.parentNode is not doc.documentElement:
            continue
        for o in _hijos(raiz):
            nombre = o.getAttribute("Name")
            meta = _pedir(dv, "GET", f"GlobalOptionSetDefinitions(Name='{nombre}')")
            lista.append((9, meta["MetadataId"], nombre))
    for app in doc.getElementsByTagName("AppModule"):
        nombre = app.getElementsByTagName("UniqueName")[0].firstChild.data
        filas = _pedir(dv, "GET", f"appmodules?$select=appmoduleid&$filter=uniquename eq '{nombre}'")["value"]
        lista.append((80, filas[0]["appmoduleid"], nombre))
    return lista


def main():
    from dataverse_api import Dataverse
    from importar_solucion import _errores_del_trabajo, reencender_steps, steps_apagados

    dv = Dataverse()
    with open(TRADUCCIONES, encoding="utf-8") as f:
        traducciones = json.load(f)
    principal = _leer(_exportar(dv, PRINCIPAL), "customizations.xml")

    lista = componentes(dv, principal)
    print("componentes a agregar al parche:", len(lista), flush=True)
    for tipo, ident, que in lista:
        _pedir(dv, "POST", "AddSolutionComponent", {
            "ComponentId": ident, "ComponentType": tipo, "SolutionUniqueName": PARCHE,
            "AddRequiredComponents": False, "DoNotIncludeSubcomponents": tipo == 1})

    sol = _pedir(dv, "GET", f"solutions?$select=solutionid&$filter=uniquename eq '{PARCHE}'")["value"][0]
    _pedir(dv, "PATCH", f"solutions({sol['solutionid']})", {"version": VERSION})

    zbytes = _exportar(dv, PARCHE)
    antes = _leer(zbytes, "customizations.xml")
    nuevo, agregadas = agregar_3082(antes, traducciones)
    print("etiquetas visibles en el parche:", len(etiquetas_visibles(antes)), "| a agregar:", agregadas, flush=True)

    if agregadas:
        entrada = zipfile.ZipFile(io.BytesIO(zbytes))
        salida = io.BytesIO()
        with zipfile.ZipFile(salida, "w", zipfile.ZIP_DEFLATED) as z:
            for info in entrada.infolist():
                datos = entrada.read(info.filename)
                if info.filename == "customizations.xml":
                    datos = nuevo.encode("utf-8")
                z.writestr(info, datos)
        apagados = set(steps_apagados(dv, "MPPP"))
        trabajo = str(uuid.uuid4())
        _pedir(dv, "POST", "ImportSolution", {
            "OverwriteUnmanagedCustomizations": True, "PublishWorkflows": False,
            "CustomizationFile": base64.b64encode(salida.getvalue()).decode("ascii"),
            "ImportJobId": trabajo})
        problemas = _errores_del_trabajo(dv, trabajo)
        _pedir(dv, "POST", "PublishAllXml", {})
        rotos = sorted(set(steps_apagados(dv, "MPPP")) - apagados)
        if rotos:
            problemas += [f"step apagado sin recuperar: {s}" for s in reencender_steps(dv, "MPPP", rotos)]
        print("problemas de la importación:", problemas or "ninguno", flush=True)

    final = _exportar(dv, PARCHE)
    destino = os.path.join(_RAIZ, "solution", f"{PARCHE}_{VERSION.rsplit('.', 1)[1]}_unmanaged.zip")
    with open(destino, "wb") as f:
        f.write(final)
    print("export:", destino)

    despues = _leer(_exportar(dv, PRINCIPAL), "customizations.xml")
    previas, ahora = etiquetas_visibles(principal), etiquetas_visibles(despues)
    sin_es = [t for t, es in ahora if es is None]
    distintas = [(t, es) for t, es in ahora if es is not None and es != traducciones.get(t, t)]
    cambio_1033 = sorted(t for t, _ in previas) != sorted(t for t, _ in ahora)
    print(f"principal: {len(ahora)} etiquetas visibles | sin 3082: {len(sin_es)} | "
          f"3082 distinto al esperado: {len(distintas)} | cambió algún 1033: {cambio_1033}")
    for fila in sorted(set(sin_es))[:20]:
        print("  sin 3082:", fila)
    for fila in sorted(set(distintas))[:20]:
        print("  distinto:", fila)


if __name__ == "__main__":
    main()
