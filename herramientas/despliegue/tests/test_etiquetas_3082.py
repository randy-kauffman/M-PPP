import os
import sys
import unittest
from xml.dom import minidom

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from etiquetas_3082 import agregar_3082, etiquetas_visibles  # noqa: E402

XML = (
    '<ImportExportXml xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">'
    '<entity><LocalizedNames><LocalizedName description="Gestion" languagecode="1033"/></LocalizedNames>'
    '<LocalizedCollectionNames><LocalizedCollectionName description="Planes" languagecode="1033"/></LocalizedCollectionNames>'
    '<Descriptions><Description description="Ayuda" languagecode="1033"/></Descriptions>'
    '<attribute><displaynames><displayname description="Owner" languagecode="1033"/></displaynames>'
    '<optionset><displaynames><displayname description="Status" languagecode="1033"/></displaynames>'
    '<states><state><labels><label description="Active" languagecode="1033"/></labels></state></states></optionset>'
    '</attribute></entity>'
    '<tab><labels><label description="General" languagecode="1033"/></labels></tab>'
    '<cell><labels><label description="" languagecode="1033"/></labels></cell>'
    '<section><labels><label description="Datos" languagecode="1033"/>'
    '<label description="Ya estaba" languagecode="3082"/></labels></section>'
    '<Workflow><LocalizedNames><LocalizedName description="CF - x" languagecode="1033"/></LocalizedNames></Workflow>'
    '</ImportExportXml>')

TRADUCCIONES = {"Gestion": "Gestión", "Owner": "Propietario", "Active": "Activo"}


def etiquetas(xml, codigo):
    doc = minidom.parseString(xml)
    return [e.getAttribute("description") for e in doc.getElementsByTagName("*")
            if e.getAttribute("languagecode") == codigo]


class Agregar3082(unittest.TestCase):
    def test_traduce_lo_que_figura_y_copia_el_resto(self):
        salida, agregadas = agregar_3082(XML, TRADUCCIONES)
        self.assertEqual(agregadas, 5)
        self.assertEqual(etiquetas(salida, "3082"),
                         ["Gestión", "Planes", "Propietario", "Activo", "General", "Ya estaba"])

    def test_no_toca_ningun_1033(self):
        salida, _ = agregar_3082(XML, TRADUCCIONES)
        self.assertEqual(etiquetas(salida, "1033"), etiquetas(XML, "1033"))

    def test_es_repetible(self):
        una, _ = agregar_3082(XML, TRADUCCIONES)
        dos, agregadas = agregar_3082(una, TRADUCCIONES)
        self.assertEqual(agregadas, 0)
        self.assertEqual(dos, una)

    def test_conserva_los_espacios_de_nombres(self):
        salida, _ = agregar_3082(XML, TRADUCCIONES)
        self.assertIn('xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"', salida)

    def test_visibles_excluye_descripciones_nombres_tecnicos_y_vacias(self):
        textos = [t1033 for t1033, _ in etiquetas_visibles(XML)]
        self.assertEqual(textos, ["Gestion", "Planes", "Owner", "Active", "General", "Datos"])


if __name__ == "__main__":
    unittest.main()
