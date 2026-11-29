using System;
using System.Linq;
using Microsoft.Xrm.Sdk;
using Sanic.Mppp.Plugins.Api;
using Sanic.Mppp.Plugins.Datos;
using Sanic.Mppp.Plugins.Dominio;
using Sanic.Mppp.Plugins.Tests.Apoyo;
using Sanic.Mppp.Plugins.Tests.Dobles;
using Xunit;

namespace Sanic.Mppp.Plugins.Tests.Unitarias.Api
{
    /// <summary>
    /// DN-11: la Custom API `sanic_mppp_capi_alertaratrasos` sobre el doble en memoria: una alerta de Bitácora por solicitud,
    /// sin repetir antes de 8 h, un aviso por solicitud y destinatario (directo o por equipo), destinatarios sin repetidos, nada
    /// escrito si nada está atrasado, error de configuración, número fijo de consultas y HTML escapado.
    /// </summary>
    public class AlertarAtrasosTests
    {
        private static readonly DateTime Ahora = new DateTime(2026, 11, 28, 18, 0, 0, DateTimeKind.Utc);

        private readonly OrganizationServiceEnMemoria _svc = new OrganizationServiceEnMemoria();
        private readonly Guid _rolEjecutivo;
        private readonly Guid _rolSupervisor;

        public AlertarAtrasosTests()
        {
            _rolEjecutivo = _svc.Sembrar(new Entity(TablasNativas.Rol) { ["name"] = TablasNativas.RolEjecutivo });
            _rolSupervisor = _svc.Sembrar(new Entity(TablasNativas.Rol) { ["name"] = TablasNativas.RolSupervisor });
            Parametros(24, 24, 24, 24, 8);
        }

        // ------------------------------------------------------------------ armado del escenario

        private void Parametros(int porClasificar, int sinFinalizar, int sinDigitar, int sinAprobar, int repetir)
        {
            Parametro(AlertarAtrasos.ParametroHorasPorClasificar, porClasificar.ToString());
            Parametro(AlertarAtrasos.ParametroHorasSinFinalizar, sinFinalizar.ToString());
            Parametro(AlertarAtrasos.ParametroHorasSinDigitar, sinDigitar.ToString());
            Parametro(AlertarAtrasos.ParametroHorasSinAprobar, sinAprobar.ToString());
            Parametro(AlertarAtrasos.ParametroHorasRepetir, repetir.ToString());
        }

        private void Parametro(string nombre, string valor) =>
            _svc.Sembrar(new Entity(Tablas.Parametro)
            {
                ["sanic_nombre"] = nombre, ["sanic_version"] = 1, ["sanic_valor"] = valor, ["statecode"] = new OptionSetValue(Tablas.Activo),
            });

        private Guid Usuario(string correo, Guid? rolDirecto = null, bool deshabilitado = false)
        {
            var id = _svc.Sembrar(new Entity(TablasNativas.Usuario) { ["internalemailaddress"] = correo, ["isdisabled"] = deshabilitado });
            if (rolDirecto.HasValue)
            {
                _svc.Sembrar(new Entity(TablasNativas.UsuarioRol) { ["systemuserid"] = id, ["roleid"] = rolDirecto.Value });
            }

            return id;
        }

        private Guid Solicitud(string numero, EstadoDeLaSolicitud estado, double recibidaHaceHoras) =>
            _svc.Sembrar(new Entity(TablasHistorico.Solicitud)
            {
                ["sanic_nombre"] = numero, ["sanic_estadoprocesamiento"] = new OptionSetValue((int)estado),
                ["sanic_fecharecibido"] = Ahora.AddHours(-recibidaHaceHoras),
            });

        private void Fila(Guid solicitud, int numero, EstadoDeLaFila estado, double? validadaHace, double? digitadaHace = null)
        {
            var e = new Entity(TablasHistorico.Fila)
            {
                ["sanic_solicitudid"] = new EntityReference(TablasHistorico.Solicitud, solicitud), ["sanic_numerofila"] = numero,
                ["sanic_estado"] = new OptionSetValue((int)estado),
            };
            if (validadaHace.HasValue) e["sanic_fechavalidada"] = Ahora.AddHours(-validadaHace.Value);
            if (digitadaHace.HasValue) e["sanic_fechadigitada"] = Ahora.AddHours(-digitadaHace.Value);
            _svc.Sembrar(e);
        }

        private void AlertaPrevia(Guid solicitud, double haceHoras) =>
            _svc.Sembrar(new Entity(TablasHistorico.Bitacora)
            {
                ["sanic_solicitudid"] = new EntityReference(TablasHistorico.Solicitud, solicitud),
                ["sanic_evento"] = new OptionSetValue((int)EventoDeBitacora.AlertaDeAtraso),
                ["sanic_fechaevento"] = Ahora.AddHours(-haceHoras),
            });

        private ResultadoDeAlertas Correr() => new AlertarAtrasos(
            new AtrasosDataverse(_svc), new SolicitudesDataverse(_svc), new CatalogosDataverse(_svc), new AvisosDataverse(_svc)).Ejecutar(Ahora);

        private int Consultas() => _svc.Llamadas.Count(l => l.Operacion == "RetrieveMultiple");

        private Entity[] Alertas(Guid? solicitud = null) =>
            _svc.Registros(TablasHistorico.Bitacora)
                .Where(b => b.GetAttributeValue<OptionSetValue>("sanic_evento").Value == (int)EventoDeBitacora.AlertaDeAtraso
                            && b.Contains("sanic_actortexto") == false
                            && b.GetAttributeValue<OptionSetValue>("sanic_origen") != null
                            && (!solicitud.HasValue || b.GetAttributeValue<EntityReference>("sanic_solicitudid").Id == solicitud.Value))
                .ToArray();

        // ------------------------------------------------------------------ Bitácora

        [Fact]
        public void Escribe_un_evento_de_alerta_por_solicitud_atrasada_con_origen_api_fila_cero_y_el_detalle()
        {
            var a = Solicitud("MPPP-00000001", EstadoDeLaSolicitud.NoReconocida, 30);
            var b = Solicitud("MPPP-00000002", EstadoDeLaSolicitud.NoEsCorreoNuevo, 50);
            Solicitud("MPPP-00000003", EstadoDeLaSolicitud.NoReconocida, 2); // no llega al umbral

            var r = Correr();

            Assert.Equal(2, r.Cantidad);
            var ea = Assert.Single(Alertas(a));
            Assert.Single(Alertas(b));
            Assert.Equal((int)OrigenDelEvento.CustomAPI, ea.GetAttributeValue<OptionSetValue>("sanic_origen").Value);
            Assert.Equal(0, ea.GetAttributeValue<int>("sanic_numerofila"));
            Assert.Equal(Ahora, ea.GetAttributeValue<DateTime>("sanic_fechaevento"));
            Assert.Equal("Por clasificar sin atender desde hace 30 h.", ea.GetAttributeValue<string>("sanic_detalle"));
        }

        [Fact]
        public void No_repite_la_alerta_dentro_de_las_horas_de_repetir_y_si_despues()
        {
            var reciente = Solicitud("MPPP-00000001", EstadoDeLaSolicitud.NoReconocida, 40);
            AlertaPrevia(reciente, 7.5);
            var vieja = Solicitud("MPPP-00000002", EstadoDeLaSolicitud.NoReconocida, 40);
            AlertaPrevia(vieja, 8);
            AlertaPrevia(vieja, 30); // la que cuenta es la más nueva (hace 8 h), no la primera que aparezca

            var r = Correr();

            Assert.Equal(1, r.Cantidad);
            Assert.Empty(Alertas(reciente).Where(e => e.Contains("sanic_detalle")));
            Assert.Single(Alertas(vieja).Where(e => e.Contains("sanic_detalle")));
        }

        [Fact]
        public void Una_solicitud_atrasada_por_varias_situaciones_deja_un_solo_evento_con_todas()
        {
            var s = Solicitud("MPPP-00000001", EstadoDeLaSolicitud.EnProceso, 30);
            Fila(s, 1, EstadoDeLaFila.Validada, 29);
            Fila(s, 2, EstadoDeLaFila.Digitada, 29, 26);
            Fila(s, 3, EstadoDeLaFila.Aprobada, 29, 28); // cerrada: ni se lee

            Correr();

            var e = Assert.Single(Alertas(s));
            Assert.Equal("Sin finalizar, recibida hace 30 h; 1 fila sin digitar desde hace 29 h; 1 fila sin aprobar desde hace 26 h.",
                e.GetAttributeValue<string>("sanic_detalle"));
        }

        // ------------------------------------------------------------------ avisos dentro de la app

        [Fact]
        public void Crea_un_aviso_por_solicitud_y_por_ejecutivo_o_supervisor_habilitado_directo_o_por_equipo()
        {
            var ejecutivo = Usuario("ana@x.com", _rolEjecutivo);
            var supervisor = Usuario("sup@x.com", _rolSupervisor);
            Usuario("baja@x.com", _rolEjecutivo, deshabilitado: true);
            Usuario("otro@x.com"); // sin rol
            var porEquipo = Usuario("equipo@x.com");
            var equipo = Guid.NewGuid();
            _svc.Sembrar(new Entity(TablasNativas.RolDeEquipo) { ["teamid"] = equipo, ["roleid"] = _rolEjecutivo });
            _svc.Sembrar(new Entity(TablasNativas.MiembroDeEquipo) { ["teamid"] = equipo, ["systemuserid"] = porEquipo });
            Solicitud("MPPP-00000001", EstadoDeLaSolicitud.NoReconocida, 30);
            Solicitud("MPPP-00000002", EstadoDeLaSolicitud.NoReconocida, 31);

            Correr();

            var avisos = _svc.Registros(TablasNativas.Notificacion);
            Assert.Equal(6, avisos.Count); // 3 destinatarios x 2 solicitudes
            var duenos = avisos.Select(a => a.GetAttributeValue<EntityReference>("ownerid").Id).Distinct().OrderBy(x => x).ToArray();
            Assert.Equal(new[] { ejecutivo, supervisor, porEquipo }.OrderBy(x => x).ToArray(), duenos);
            Assert.Equal(3, avisos.Count(a => a.GetAttributeValue<string>("title") == "Solicitud MPPP-00000001 atrasada"));
            Assert.All(avisos.Where(a => a.GetAttributeValue<string>("title").EndsWith("0001 atrasada")),
                a => Assert.Equal("Por clasificar sin atender desde hace 30 h.", a.GetAttributeValue<string>("body")));
        }

        // ------------------------------------------------------------------ destinatarios y salida

        [Fact]
        public void Los_destinatarios_son_los_correos_de_los_usuarios_mas_la_lista_fija_sin_repetidos_sin_distinguir_mayusculas()
        {
            Usuario("Ana@X.com", _rolEjecutivo);
            Usuario("sup@x.com", _rolSupervisor);
            Usuario("sin-rol@x.com");
            Parametro(AlertarAtrasos.ParametroCorreos, "[\"ANA@x.com\",\" buzon@x.com \",\"\"]");
            Parametro(AlertarAtrasos.ParametroTeamsChatId, " 19:abc@thread.v2 ");
            Solicitud("MPPP-00000001", EstadoDeLaSolicitud.NoReconocida, 30);

            var r = Correr();

            Assert.Equal("Ana@X.com;sup@x.com;buzon@x.com", r.Destinatarios);
            Assert.Equal("19:abc@thread.v2", r.TeamsChatId);
            Assert.Equal("MPPP: 1 solicitud(es) atrasada(s)", r.Asunto);
        }

        [Fact]
        public void Sin_correos_ni_chat_en_los_parametros_se_toman_como_vacios()
        {
            Usuario("ana@x.com", _rolEjecutivo);
            Solicitud("MPPP-00000001", EstadoDeLaSolicitud.NoReconocida, 30);

            var r = Correr();

            Assert.Equal("ana@x.com", r.Destinatarios);
            Assert.Equal(string.Empty, r.TeamsChatId);
        }

        [Fact]
        public void Un_chat_en_blanco_cargado_como_un_espacio_es_vacio()
        {
            // La columna `sanic_valor` es requerida: "sin chat" se carga como un espacio.
            Parametro(AlertarAtrasos.ParametroTeamsChatId, " ");
            Solicitud("MPPP-00000001", EstadoDeLaSolicitud.NoReconocida, 30);
            Assert.Equal(string.Empty, Correr().TeamsChatId);
        }

        [Fact]
        public void Con_solo_la_lista_fija_y_sin_ejecutivos_igual_alerta_y_escribe()
        {
            Parametro(AlertarAtrasos.ParametroCorreos, "[\"buzon@x.com\"]");
            var s = Solicitud("MPPP-00000001", EstadoDeLaSolicitud.NoReconocida, 30);

            var r = Correr();

            Assert.Equal("buzon@x.com", r.Destinatarios);
            Assert.Single(Alertas(s));
            Assert.Empty(_svc.Registros(TablasNativas.Notificacion));
        }

        [Fact]
        public void Si_nada_esta_atrasado_devuelve_vacio_y_no_escribe_nada()
        {
            Usuario("ana@x.com", _rolEjecutivo);
            Solicitud("MPPP-00000001", EstadoDeLaSolicitud.NoReconocida, 2);
            Solicitud("MPPP-00000002", EstadoDeLaSolicitud.Cerrada, 500);

            var r = Correr();

            Assert.Equal(0, r.Cantidad);
            Assert.Equal((string.Empty, string.Empty, string.Empty, string.Empty), (r.Asunto, r.CuerpoHtml, r.Destinatarios, r.TeamsChatId));
            Assert.DoesNotContain(_svc.Llamadas, l => l.Operacion == "Create" || l.Operacion == "Update" || l.Operacion == "Delete");
        }

        [Fact]
        public void El_cuerpo_es_una_tabla_con_la_fecha_en_la_zona_horaria_y_todo_escapado()
        {
            Parametro("respuesta.zonahoraria", "-06:00");
            Solicitud("MPPP-<b>1</b>&", EstadoDeLaSolicitud.NoReconocida, 30); // recibida 2026-11-27 12:00 UTC = 06:00 en -06:00

            var r = Correr();

            Assert.Contains("<table", r.CuerpoHtml);
            Assert.Contains("<th align=\"left\">Solicitud</th><th align=\"left\">Recibida</th><th align=\"left\">Qué falta</th>", r.CuerpoHtml);
            Assert.Contains("MPPP-&lt;b&gt;1&lt;/b&gt;&amp;", r.CuerpoHtml);
            Assert.DoesNotContain("<b>", r.CuerpoHtml);
            Assert.Contains("27/11/2026 06:00", r.CuerpoHtml);
            Assert.Contains("Por clasificar sin atender desde hace 30 h.", r.CuerpoHtml);
        }

        // ------------------------------------------------------------------ enlaces (addendum DN-11)

        private Guid VariableUrl(string valorPorDefecto, string valorDelEntorno = null)
        {
            var def = _svc.Sembrar(new Entity("environmentvariabledefinition") { ["schemaname"] = AlertarAtrasos.VariableUrlApp, ["defaultvalue"] = valorPorDefecto });
            if (valorDelEntorno != null)
            {
                _svc.Sembrar(new Entity("environmentvariablevalue") { ["environmentvariabledefinitionid"] = new EntityReference("environmentvariabledefinition", def), ["value"] = valorDelEntorno });
            }

            return def;
        }

        [Fact]
        public void Con_la_variable_de_entorno_el_numero_es_un_enlace_a_la_solicitud_y_al_final_va_abrir_mppp()
        {
            VariableUrl(null, "https://org.crm.dynamics.com/main.aspx?appid=7221de0a-9db6-f111-aaad-000d3a350099");
            var s = Solicitud("MPPP-00000001", EstadoDeLaSolicitud.NoReconocida, 30);

            var html = Correr().CuerpoHtml;

            Assert.Contains("<td><a href=\"https://org.crm.dynamics.com/main.aspx?appid=7221de0a-9db6-f111-aaad-000d3a350099&amp;pagetype=entityrecord&amp;etn=sanic_mppp_tbl_solicitud&amp;id=" + s.ToString("D") + "\">MPPP-00000001</a></td>", html);
            Assert.EndsWith("<p><a href=\"https://org.crm.dynamics.com/main.aspx?appid=7221de0a-9db6-f111-aaad-000d3a350099\">Abrir MPPP</a></p>", html);
        }

        [Fact]
        public void El_valor_del_entorno_gana_sobre_el_por_defecto_y_el_por_defecto_vale_si_no_hay_valor()
        {
            VariableUrl("https://defecto.example/main.aspx?appid=1");
            Solicitud("MPPP-00000001", EstadoDeLaSolicitud.NoReconocida, 30);
            Assert.Contains("https://defecto.example/main.aspx?appid=1&amp;pagetype=entityrecord", Correr().CuerpoHtml);
        }

        [Fact]
        public void Sin_variable_o_vacia_o_con_esquema_peligroso_el_cuerpo_es_identico_al_de_siempre()
        {
            Solicitud("MPPP-00000001", EstadoDeLaSolicitud.NoReconocida, 30);
            var sinVariable = Correr().CuerpoHtml;
            Assert.DoesNotContain("<a ", sinVariable);
            Assert.EndsWith("</table>", sinVariable);

            foreach (var raro in new[] { "", "   ", "javascript:alert(1)", "/main.aspx?appid=1" })
            {
                var otro = new AlertarAtrasosTests();
                otro.VariableUrl("x", raro);
                otro.Solicitud("MPPP-00000001", EstadoDeLaSolicitud.NoReconocida, 30);
                Assert.Equal(sinVariable, otro.Correr().CuerpoHtml);
            }
        }

        [Fact]
        public void Una_base_sin_signo_de_pregunta_usa_pregunta_y_los_atributos_van_escapados()
        {
            VariableUrl(null, "https://x.example/app\"><script>");
            Solicitud("MPPP-<b>1</b>", EstadoDeLaSolicitud.NoReconocida, 30);

            var html = Correr().CuerpoHtml;

            Assert.Contains("https://x.example/app&quot;&gt;&lt;script&gt;?pagetype=entityrecord&amp;etn=", html);
            Assert.DoesNotContain("<script>", html);
            Assert.Contains(">MPPP-&lt;b&gt;1&lt;/b&gt;</a>", html);
        }

        [Fact]
        public void El_aviso_de_atraso_lleva_la_accion_abrir_solicitud_con_url_relativa_y_los_otros_avisos_no_llevan_data()
        {
            Usuario("ana@x.com", _rolEjecutivo);
            var s = Solicitud("MPPP-00000001", EstadoDeLaSolicitud.NoReconocida, 30);

            Correr();

            var aviso = Assert.Single(_svc.Registros(TablasNativas.Notificacion));
            Assert.Equal(
                "{\"actions\":[{\"title\":\"Abrir solicitud\",\"data\":{\"type\":\"url\",\"url\":\"?pagetype=entityrecord&etn=sanic_mppp_tbl_solicitud&id=" + s.ToString("D") + "\",\"navigationTarget\":\"inline\"}}]}",
                aviso.GetAttributeValue<string>("data"));

            new AvisosDataverse(_svc).AvisarAEjecutivos(s, "t", "c");
            Assert.Contains(_svc.Registros(TablasNativas.Notificacion), n => !n.Contains("data"));
        }

        [Fact]
        public void El_data_del_aviso_es_json_valido_y_cabe_en_el_limite_de_la_columna()
        {
            var json = AvisosDataverse.DatosAbrirSolicitud(Guid.NewGuid());
            using (var flujo = new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)))
            {
                Assert.NotNull(new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(System.Collections.Generic.Dictionary<string, object>),
                    new System.Runtime.Serialization.Json.DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }).ReadObject(flujo));
            }

            Assert.True(json.Length < 5000);
        }

        // ------------------------------------------------------------------ configuración

        [Theory]
        [InlineData(AlertarAtrasos.ParametroHorasPorClasificar)]
        [InlineData(AlertarAtrasos.ParametroHorasSinFinalizar)]
        [InlineData(AlertarAtrasos.ParametroHorasSinDigitar)]
        [InlineData(AlertarAtrasos.ParametroHorasSinAprobar)]
        [InlineData(AlertarAtrasos.ParametroHorasRepetir)]
        public void Un_parametro_de_horas_ausente_es_un_error_de_configuracion_que_lo_nombra_y_no_escribe(string faltante)
        {
            var svc = new OrganizationServiceEnMemoria();
            foreach (var nombre in new[] { AlertarAtrasos.ParametroHorasPorClasificar, AlertarAtrasos.ParametroHorasSinFinalizar, AlertarAtrasos.ParametroHorasSinDigitar,
                                           AlertarAtrasos.ParametroHorasSinAprobar, AlertarAtrasos.ParametroHorasRepetir }.Where(n => n != faltante))
            {
                svc.Sembrar(new Entity(Tablas.Parametro) { ["sanic_nombre"] = nombre, ["sanic_version"] = 1, ["sanic_valor"] = "24", ["statecode"] = new OptionSetValue(Tablas.Activo) });
            }

            svc.Sembrar(new Entity(TablasHistorico.Solicitud) { ["sanic_nombre"] = "MPPP-1", ["sanic_estadoprocesamiento"] = new OptionSetValue((int)EstadoDeLaSolicitud.NoReconocida), ["sanic_fecharecibido"] = Ahora.AddHours(-99) });

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => new AlertarAtrasos(
                new AtrasosDataverse(svc), new SolicitudesDataverse(svc), new CatalogosDataverse(svc), new AvisosDataverse(svc)).Ejecutar(Ahora));

            Assert.Contains(faltante, ex.Message);
            Assert.DoesNotContain(svc.Llamadas, l => l.Operacion == "Create");
        }

        [Fact]
        public void Un_parametro_de_horas_que_no_es_numero_es_un_error_de_configuracion()
        {
            _svc.Registros(Tablas.Parametro); // ya sembrados: se agrega una versión más nueva y rota
            _svc.Sembrar(new Entity(Tablas.Parametro) { ["sanic_nombre"] = AlertarAtrasos.ParametroHorasRepetir, ["sanic_version"] = 2, ["sanic_valor"] = "ocho", ["statecode"] = new OptionSetValue(Tablas.Activo) });
            var ex = Assert.Throws<InvalidPluginExecutionException>(Correr);
            Assert.Contains(AlertarAtrasos.ParametroHorasRepetir, ex.Message);
        }

        [Fact]
        public void Una_lista_de_correos_que_no_es_json_de_textos_es_un_error_de_configuracion()
        {
            Parametro(AlertarAtrasos.ParametroCorreos, "ana@x.com");
            var ex = Assert.Throws<InvalidPluginExecutionException>(Correr);
            Assert.Contains(AlertarAtrasos.ParametroCorreos, ex.Message);
        }

        // ------------------------------------------------------------------ número fijo de consultas

        [Fact]
        public void El_numero_de_consultas_no_depende_de_cuantas_solicitudes_filas_ni_usuarios_hay()
        {
            Usuario("ana@x.com", _rolEjecutivo);
            var una = Solicitud("MPPP-00000001", EstadoDeLaSolicitud.EnProceso, 30);
            Fila(una, 1, EstadoDeLaFila.Validada, 29);
            Correr();
            var conPocas = Consultas();

            var otro = new AlertarAtrasosTests();
            otro.Usuario("ana@x.com", otro._rolEjecutivo);
            otro.Usuario("bea@x.com", otro._rolSupervisor);
            for (var i = 0; i < 25; i++)
            {
                var s = otro.Solicitud("MPPP-" + i, i % 2 == 0 ? EstadoDeLaSolicitud.EnProceso : EstadoDeLaSolicitud.NoEsCorreoNuevo, 40);
                for (var f = 1; f <= 4; f++) otro.Fila(s, f, EstadoDeLaFila.Validada, 30);
            }

            otro.Correr();

            Assert.True(conPocas >= 8, "se esperaba un puñado de consultas");
            // El caso grande arma la misma cantidad de consultas: ninguna por solicitud, por fila ni por usuario.
            Assert.Equal(conPocas, otro.Consultas());
        }

        [Fact]
        public void Con_mas_solicitudes_que_una_tanda_las_consultas_crecen_por_tanda_y_se_alerta_el_tope()
        {
            var total = AtrasosDataverse.TamanoDeTanda + 1;
            for (var i = 0; i < total; i++) Solicitud("MPPP-" + i, EstadoDeLaSolicitud.NoReconocida, 30);

            var r = Correr();

            Assert.Equal(AlertarAtrasos.MaximoPorCorrida, r.Cantidad); // se LEE todo, pero solo se alerta el tope
            // Dos tandas de Bitácora (501 ids con tandas de 500); no hay En proceso, así que ninguna de filas.
            var deBitacora = _svc.Llamadas.Count(l => l.Operacion == "RetrieveMultiple" && l.Entidad == TablasHistorico.Bitacora);
            Assert.Equal(2, deBitacora);
        }

        // ------------------------------------------------------------------ tope por corrida y aislamiento

        [Fact]
        public void Alerta_como_mucho_50_por_corrida_las_mas_viejas_y_las_otras_10_en_la_siguiente()
        {
            Usuario("ana@x.com", _rolEjecutivo);
            var ids = new System.Collections.Generic.List<Guid>();
            for (var i = 0; i < 60; i++) ids.Add(Solicitud("MPPP-" + i.ToString("000"), EstadoDeLaSolicitud.NoReconocida, 100 + i)); // la 59 es la más vieja

            var primera = Correr();

            Assert.Equal(AlertarAtrasos.MaximoPorCorrida, primera.Cantidad);
            Assert.Equal("MPPP: 50 solicitud(es) atrasada(s)", primera.Asunto);
            var alertadas = ids.Where(id => Alertas(id).Any(e => e.Contains("sanic_detalle"))).ToList();
            Assert.Equal(50, alertadas.Count);
            Assert.Equal(ids.Skip(10), alertadas); // quedaron afuera las 10 más nuevas (índices 0 a 9)
            Assert.Equal(50, _svc.Registros(TablasNativas.Notificacion).Count);

            var segunda = Correr(); // las 50 recién alertadas están dentro de las 8 h de repetir: salen las 10 que faltaban

            Assert.Equal(10, segunda.Cantidad);
            Assert.All(ids.Take(10), id => Assert.Single(Alertas(id), e => e.Contains("sanic_detalle")));
            Assert.Equal(60, _svc.Registros(TablasHistorico.Bitacora).Count(b => b.GetAttributeValue<OptionSetValue>("sanic_evento").Value == (int)EventoDeBitacora.AlertaDeAtraso));
        }

        [Fact]
        public void El_resumen_de_50_solicitudes_en_el_peor_caso_cabe_en_un_mensaje_de_teams()
        {
            for (var i = 0; i < 50; i++)
            {
                var s = Solicitud("MPPP-" + (10000000 + i), EstadoDeLaSolicitud.EnProceso, 99999);
                Fila(s, 1, EstadoDeLaFila.Validada, 99999);
                Fila(s, 2, EstadoDeLaFila.Digitada, 99999, 99999);
            }

            var r = Correr();

            Assert.Equal(50, r.Cantidad);
            Assert.True(System.Text.Encoding.UTF8.GetByteCount(r.CuerpoHtml) < 28 * 1024, "el cuerpo tiene que quedar bajo ~28 KB");
        }

        [Fact]
        public void Un_aviso_que_falla_para_un_usuario_no_corta_a_los_demas_ni_la_bitacora_ni_la_salida()
        {
            var ana = Usuario("ana@x.com", _rolEjecutivo);
            var rota = Usuario("rota@x.com", _rolEjecutivo);
            var sup = Usuario("sup@x.com", _rolSupervisor);
            var a = Solicitud("MPPP-00000001", EstadoDeLaSolicitud.NoReconocida, 30);
            var b = Solicitud("MPPP-00000002", EstadoDeLaSolicitud.NoReconocida, 31);
            var rastro = new System.Collections.Generic.List<string>();
            var servicio = new FallaAvisosDe(_svc, rota);

            var r = new AlertarAtrasos(new AtrasosDataverse(servicio), new SolicitudesDataverse(servicio), new CatalogosDataverse(servicio), new AvisosDataverse(servicio), rastro.Add).Ejecutar(Ahora);

            Assert.Equal(2, r.Cantidad);
            Assert.Equal("ana@x.com;rota@x.com;sup@x.com", r.Destinatarios);
            Assert.Single(Alertas(a), e => e.Contains("sanic_detalle"));
            Assert.Single(Alertas(b), e => e.Contains("sanic_detalle"));
            var duenos = _svc.Registros(TablasNativas.Notificacion).Select(n => n.GetAttributeValue<EntityReference>("ownerid").Id).ToList();
            Assert.Equal(4, duenos.Count); // ana y sup, por las dos solicitudes
            Assert.DoesNotContain(rota, duenos);
            Assert.Equal(2, duenos.Count(d => d == ana));
            Assert.Equal(2, duenos.Count(d => d == sup));
            Assert.Equal(2, rastro.Count);
            Assert.DoesNotContain(rastro, l => l.Contains("MPPP-") || l.Contains("rota@") || l.Contains(rota.ToString()));
        }

        /// <summary>Un servicio que se rompe al crear el aviso de UN usuario y deja pasar todo lo demás.</summary>
        private sealed class FallaAvisosDe : IOrganizationService
        {
            private readonly OrganizationServiceEnMemoria _real;
            private readonly Guid _usuario;

            public FallaAvisosDe(OrganizationServiceEnMemoria real, Guid usuario)
            {
                _real = real;
                _usuario = usuario;
            }

            public Guid Create(Entity entity)
            {
                if (entity.LogicalName == TablasNativas.Notificacion && entity.GetAttributeValue<EntityReference>("ownerid")?.Id == _usuario)
                {
                    throw new InvalidOperationException("falla simulada con datos: rota@x.com MPPP-00000001");
                }

                return _real.Create(entity);
            }

            public Entity Retrieve(string entityName, Guid id, Microsoft.Xrm.Sdk.Query.ColumnSet columnSet) => _real.Retrieve(entityName, id, columnSet);
            public void Update(Entity entity) => _real.Update(entity);
            public void Delete(string entityName, Guid id) => _real.Delete(entityName, id);
            public OrganizationResponse Execute(OrganizationRequest request) => _real.Execute(request);
            public void Associate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities) => _real.Associate(entityName, entityId, relationship, relatedEntities);
            public void Disassociate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities) => _real.Disassociate(entityName, entityId, relationship, relatedEntities);
            public EntityCollection RetrieveMultiple(Microsoft.Xrm.Sdk.Query.QueryBase query) => _real.RetrieveMultiple(query);
        }

        // ------------------------------------------------------------------ el envoltorio IPlugin

        [Fact]
        public void El_plugin_devuelve_las_cinco_salidas_con_el_servicio_system_y_la_fecha_del_contexto()
        {
            Usuario("ana@x.com", _rolEjecutivo);
            Solicitud("MPPP-00000001", EstadoDeLaSolicitud.NoReconocida, 30);
            var proveedor = new ContextoDePluginSimulado(_svc, Ahora);

            new AlertarAtrasosApi().Execute(proveedor);

            var salidas = proveedor.Contexto.OutputParameters;
            Assert.Equal(1, salidas[AlertarAtrasosApi.SalidaCantidad]);
            Assert.Equal("ana@x.com", salidas[AlertarAtrasosApi.SalidaDestinatarios]);
            Assert.Equal("MPPP: 1 solicitud(es) atrasada(s)", salidas[AlertarAtrasosApi.SalidaAsunto]);
            Assert.Equal(string.Empty, salidas[AlertarAtrasosApi.SalidaTeamsChatId]);
            Assert.Contains("MPPP-00000001", (string)salidas[AlertarAtrasosApi.SalidaCuerpoHtml]);
            Assert.Null(proveedor.UsuarioDelServicio); // SYSTEM
            Assert.Contains("termina", proveedor.Trace.Todo);
        }

        [Fact]
        public void El_plugin_sin_nada_atrasado_devuelve_las_cinco_salidas_vacias()
        {
            var proveedor = new ContextoDePluginSimulado(_svc, Ahora);
            new AlertarAtrasosApi().Execute(proveedor);
            var salidas = proveedor.Contexto.OutputParameters;
            Assert.Equal(0, salidas[AlertarAtrasosApi.SalidaCantidad]);
            Assert.Equal(string.Empty, salidas[AlertarAtrasosApi.SalidaAsunto]);
            Assert.Equal(string.Empty, salidas[AlertarAtrasosApi.SalidaCuerpoHtml]);
            Assert.Equal(string.Empty, salidas[AlertarAtrasosApi.SalidaDestinatarios]);
            Assert.Equal(string.Empty, salidas[AlertarAtrasosApi.SalidaTeamsChatId]);
        }

        [Fact]
        public void El_plugin_deja_pasar_el_error_de_configuracion_y_oculta_cualquier_otro()
        {
            var vacio = new OrganizationServiceEnMemoria();
            var ex = Assert.Throws<InvalidPluginExecutionException>(() => new AlertarAtrasosApi().Execute(new ContextoDePluginSimulado(vacio, Ahora)));
            Assert.Contains(AlertarAtrasos.ParametroHorasPorClasificar, ex.Message);

            // Una solicitud con el nombre vacío rompe la lectura con un texto técnico: no se expone.
            _svc.Sembrar(new Entity(TablasHistorico.Solicitud) { ["sanic_estadoprocesamiento"] = new OptionSetValue((int)EstadoDeLaSolicitud.NoReconocida), ["sanic_fecharecibido"] = Ahora });
            var otro = Assert.Throws<InvalidPluginExecutionException>(() => new AlertarAtrasosApi().Execute(new ContextoDePluginSimulado(_svc, Ahora)));
            Assert.Equal(AlertarAtrasosApi.MensajeDeErrorGenerico, otro.Message);

            Assert.Throws<InvalidPluginExecutionException>(() => new AlertarAtrasosApi().Execute(new ContextoDePluginSimulado(_svc, Ahora) { DaTrace = false }));
        }
    }
}
