"""Pruebas de `herramientas/despliegue/dn11_datos.py`. Nunca tocan la red: un Dataverse simulado en memoria."""
import os
import sys
import unittest

_AQUI = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(_AQUI))

import dn11_datos as dn  # noqa: E402


class DvSimulado:
    """Guarda las filas de la tabla de parámetros y atiende los GET con filtro por nombre, POST y PATCH."""

    org = "https://simulado"

    def __init__(self, filas=()):
        self.filas = [dict(f, sanic_mppp_tbl_parametroid=f"id{i}") for i, f in enumerate(filas)]
        self.escrituras = []

    def call(self, metodo, ruta, cuerpo=None, **_):
        if metodo == "GET":
            nombre = ruta.split("sanic_nombre eq '")[1].split("'")[0]
            return 200, {"value": [f for f in self.filas if f["sanic_nombre"] == nombre]}, {}
        self.escrituras.append((metodo, ruta, cuerpo))
        if metodo == "POST":
            self.filas.append(dict(cuerpo, statecode=0, sanic_mppp_tbl_parametroid=f"nuevo{len(self.filas)}"))
        else:
            id_ = ruta.split("(")[1].rstrip(")")
            next(f for f in self.filas if f["sanic_mppp_tbl_parametroid"] == id_).update(cuerpo)
        return 204, {}, {}


def fila(nombre, valor, version=1, estado=0):
    return {"sanic_nombre": nombre, "sanic_valor": valor, "sanic_version": version, "statecode": estado}


def playbook(nombre):
    return next(f for f in dn.filas_del_playbook("playbooks/datos/parametros.md") if f["sanic_nombre"] == nombre)


class Pruebas(unittest.TestCase):
    def test_correos_a_json_y_validacion(self):
        self.assertEqual(dn.correos_a_json("a@b.com, c@d.org"), '["a@b.com", "c@d.org"]')
        with self.assertRaises(ValueError):
            dn.correos_a_json("no-es-correo")
        with self.assertRaises(ValueError):
            dn.correos_a_json(" , ")

    def test_validar_chat(self):
        self.assertEqual(dn.validar_chat(" 19:abc@thread.v2 "), "19:abc@thread.v2")
        with self.assertRaises(ValueError):
            dn.validar_chat("abc")

    def test_el_playbook_trae_los_siete_y_sin_datos_reales_en_los_divergentes(self):
        for n in dn.HORAS + dn.DIVERGENTES:
            playbook(n)
        self.assertEqual(playbook(dn.CORREOS)["sanic_valor"], "[]")
        self.assertEqual(playbook(dn.CHAT)["sanic_valor"].strip(), "")
        self.assertEqual([playbook(n)["sanic_valor"] for n in dn.HORAS], ["24", "24", "24", "24", "8"])

    def test_horas_se_crean_si_faltan_y_son_idempotentes(self):
        dv, informe = DvSimulado(), []
        self.assertEqual(sum(dn.paso_horas(dv, playbook(n), False, informe) for n in dn.HORAS), 5)
        self.assertEqual(sum(dn.paso_horas(dv, playbook(n), False, informe) for n in dn.HORAS), 0)

    def test_horas_con_otro_valor_se_denuncian_y_no_se_tocan(self):
        dv = DvSimulado([fila("atraso.horas.repetir", "12")])
        with self.assertRaises(ValueError):
            dn.paso_horas(dv, playbook("atraso.horas.repetir"), False, [])
        self.assertEqual(dv.escrituras, [])

    def test_horas_con_la_fila_inactiva_crean_la_version_siguiente(self):
        dv = DvSimulado([fila("atraso.horas.repetir", "8", version=1, estado=1), fila("atraso.horas.repetir", "6", version=2, estado=1)])
        self.assertEqual(dn.paso_horas(dv, playbook("atraso.horas.repetir"), False, []), 1)
        creada = dv.escrituras[0][2]
        self.assertEqual((dv.escrituras[0][0], creada["sanic_version"], creada["sanic_valor"]), ("POST", 3, "8"))
        self.assertEqual(dn.paso_horas(dv, playbook("atraso.horas.repetir"), False, []), 0)  # ya hay una activa: idempotente

    def test_solo_verificar_no_escribe(self):
        dv = DvSimulado()
        self.assertEqual(dn.paso_horas(dv, playbook("atraso.horas.repetir"), True, []), 1)
        self.assertEqual(dv.escrituras, [])

    def test_divergente_sin_opcion_crea_con_el_playbook_y_despues_no_pisa(self):
        dv = DvSimulado()
        self.assertEqual(dn.paso_divergente(dv, playbook(dn.CORREOS), None, False, []), 1)
        self.assertEqual(dv.filas[0]["sanic_valor"], "[]")
        dv.filas[0]["sanic_valor"] = '["real@x.com"]'
        self.assertEqual(dn.paso_divergente(dv, playbook(dn.CORREOS), None, False, []), 0)
        self.assertEqual(dv.filas[0]["sanic_valor"], '["real@x.com"]')

    def test_divergente_con_opcion_versiona_y_desactiva_la_anterior_una_sola_vez(self):
        dv = DvSimulado([fila(dn.CORREOS, "[]")])
        self.assertEqual(dn.paso_divergente(dv, playbook(dn.CORREOS), '["a@b.com"]', False, []), 1)
        self.assertEqual([(f["sanic_version"], f["statecode"]) for f in dv.filas], [(1, 1), (2, 0)])
        self.assertEqual(dv.filas[0]["sanic_valor"], "[]")  # la vigente anterior no se edita
        self.assertEqual(dn.paso_divergente(dv, playbook(dn.CORREOS), '["a@b.com"]', False, []), 0)

    def test_divergente_con_opcion_en_un_ambiente_sin_la_fila_la_crea_con_ese_valor(self):
        dv = DvSimulado()
        dn.paso_divergente(dv, playbook(dn.CHAT), "19:x@thread.v2", False, [])
        self.assertEqual(dv.filas[0]["sanic_valor"], "19:x@thread.v2")


if __name__ == "__main__":
    unittest.main()
