using System;
using System.Linq;
using Sanic.Mppp.Plugins.Dominio;
using Xunit;

namespace Sanic.Mppp.Plugins.Tests.Aceptacion
{
    /// <summary>DN-11: qué está atrasado (función pura <see cref="AlertasDeAtraso"/>). Pruebas del ARQUITECTO.</summary>
    public class Dn11Aceptacion
    {
        private static readonly DateTime Ahora = new DateTime(2026, 11, 28, 18, 0, 0, DateTimeKind.Utc);

        private static UmbralesDeAtraso U(int porClasificar = 24, int sinFinalizar = 24, int sinDigitar = 24, int sinAprobar = 24, int repetir = 8) =>
            new UmbralesDeAtraso { HorasPorClasificar = porClasificar, HorasSinFinalizar = sinFinalizar, HorasSinDigitar = sinDigitar, HorasSinAprobar = sinAprobar, HorasRepetir = repetir };

        private static DateTime Hace(double horas) => Ahora.AddHours(-horas);

        private static FilaParaAtraso F(int n, EstadoDeLaFila e, double? validadaHace = null, double? digitadaHace = null) => new FilaParaAtraso
        {
            Numero = n, Estado = e,
            FechaValidada = validadaHace.HasValue ? Hace(validadaHace.Value) : (DateTime?)null,
            FechaDigitada = digitadaHace.HasValue ? Hace(digitadaHace.Value) : (DateTime?)null,
        };

        private static SolicitudParaAtraso S(EstadoDeLaSolicitud estado, double recibidaHace, double? alertaHace = null, params FilaParaAtraso[] filas) => new SolicitudParaAtraso
        {
            Id = Guid.NewGuid(), Numero = "MPPP-00000123", Estado = estado, FechaRecibido = Hace(recibidaHace),
            UltimaAlerta = alertaHace.HasValue ? Hace(alertaHace.Value) : (DateTime?)null, Filas = filas,
        };

        private static AtrasoDeSolicitud Uno(SolicitudParaAtraso s, UmbralesDeAtraso u = null) => Assert.Single(AlertasDeAtraso.Evaluar(new[] { s }, u ?? U(), Ahora));

        private static void Ninguno(SolicitudParaAtraso s, UmbralesDeAtraso u = null) => Assert.Empty(AlertasDeAtraso.Evaluar(new[] { s }, u ?? U(), Ahora));

        // ================================================================== por clasificar
        [Theory]
        [InlineData(EstadoDeLaSolicitud.NoReconocida)]
        [InlineData(EstadoDeLaSolicitud.NoEsCorreoNuevo)]
        public void Por_clasificar_alerta_a_las_24_horas_justas_y_no_antes(EstadoDeLaSolicitud estado)
        {
            var a = Uno(S(estado, 24));
            var s = Assert.Single(a.Situaciones);
            Assert.Equal(SituacionDeAtraso.PorClasificar, s.Situacion);
            Assert.Equal(24, s.Horas);
            Assert.Equal("Por clasificar sin atender desde hace 24 h.", a.Detalle);

            Ninguno(S(estado, 23.99));
        }

        // ================================================================== en proceso
        [Fact]
        public void En_proceso_con_filas_abiertas_alerta_sin_finalizar_y_por_cada_fila_desde_su_estado()
        {
            var a = Uno(S(EstadoDeLaSolicitud.EnProceso, 30, null,
                F(1, EstadoDeLaFila.Validada, validadaHace: 29.5),
                F(2, EstadoDeLaFila.Validada, validadaHace: 26),
                F(3, EstadoDeLaFila.Digitada, validadaHace: 29, digitadaHace: 25.2),
                F(4, EstadoDeLaFila.Aprobada, validadaHace: 29, digitadaHace: 28)));

            Assert.Equal(new[] { SituacionDeAtraso.SinFinalizar, SituacionDeAtraso.SinDigitar, SituacionDeAtraso.SinAprobar },
                a.Situaciones.Select(x => x.Situacion));
            Assert.Equal((0, 30), (a.Situaciones[0].Filas, a.Situaciones[0].Horas));
            Assert.Equal((2, 29), (a.Situaciones[1].Filas, a.Situaciones[1].Horas)); // la más vieja, redondeada hacia abajo
            Assert.Equal((1, 25), (a.Situaciones[2].Filas, a.Situaciones[2].Horas));
            Assert.Equal("Sin finalizar, recibida hace 30 h; 2 filas sin digitar, la más vieja desde hace 29 h; 1 fila sin aprobar desde hace 25 h.", a.Detalle);
        }

        [Fact]
        public void Las_filas_se_miden_desde_su_estado_no_desde_que_llego_el_correo()
        {
            // Recibida hace 30 h, pero la fila se digitó hace 2: sin finalizar sí, sin aprobar todavía no.
            var a = Uno(S(EstadoDeLaSolicitud.EnProceso, 30, null, F(1, EstadoDeLaFila.Digitada, validadaHace: 29, digitadaHace: 2)));
            Assert.Equal(new[] { SituacionDeAtraso.SinFinalizar }, a.Situaciones.Select(x => x.Situacion));
        }

        [Fact]
        public void Una_fila_sin_su_fecha_de_estado_no_cuenta_como_fila_atrasada()
        {
            var a = Uno(S(EstadoDeLaSolicitud.EnProceso, 30, null, F(1, EstadoDeLaFila.Validada), F(2, EstadoDeLaFila.Digitada, validadaHace: 29)));
            Assert.Equal(new[] { SituacionDeAtraso.SinFinalizar }, a.Situaciones.Select(x => x.Situacion));
        }

        [Fact]
        public void En_proceso_sin_filas_abiertas_no_alerta()
        {
            Ninguno(S(EstadoDeLaSolicitud.EnProceso, 30, null, F(1, EstadoDeLaFila.Aprobada, 29, 28), F(2, EstadoDeLaFila.RechazadaEnAS400, 29)));
        }

        [Theory]
        [InlineData(EstadoDeLaSolicitud.Ingresada)]
        [InlineData(EstadoDeLaSolicitud.Rechazada)]
        [InlineData(EstadoDeLaSolicitud.Procesada)]
        [InlineData(EstadoDeLaSolicitud.Cerrada)]
        [InlineData(EstadoDeLaSolicitud.Descartada)]
        [InlineData(EstadoDeLaSolicitud.Vencida)]
        public void Los_demas_estados_nunca_alertan(EstadoDeLaSolicitud estado)
        {
            Ninguno(S(estado, 300, null, F(1, EstadoDeLaFila.Validada, validadaHace: 299)));
        }

        // ================================================================== umbrales y repetición
        [Fact]
        public void Un_umbral_en_cero_apaga_esa_situacion_y_las_demas_siguen()
        {
            var s = S(EstadoDeLaSolicitud.EnProceso, 30, null, F(1, EstadoDeLaFila.Validada, validadaHace: 29));
            var a = Uno(s, U(sinFinalizar: 0));
            Assert.Equal(new[] { SituacionDeAtraso.SinDigitar }, a.Situaciones.Select(x => x.Situacion));
            Ninguno(s, U(sinFinalizar: 0, sinDigitar: 0));
            Ninguno(S(EstadoDeLaSolicitud.NoReconocida, 300), U(porClasificar: 0));
        }

        [Fact]
        public void Cada_situacion_usa_su_propio_umbral()
        {
            var a = Uno(S(EstadoDeLaSolicitud.EnProceso, 10, null, F(1, EstadoDeLaFila.Validada, validadaHace: 9)), U(sinFinalizar: 48, sinDigitar: 8));
            Assert.Equal(new[] { SituacionDeAtraso.SinDigitar }, a.Situaciones.Select(x => x.Situacion));
        }

        [Theory]
        [InlineData(7.99, false)]
        [InlineData(8, true)]
        [InlineData(30, true)]
        public void Mientras_siga_atrasada_se_repite_cada_8_horas(double ultimaAlertaHace, bool alerta)
        {
            var r = AlertasDeAtraso.Evaluar(new[] { S(EstadoDeLaSolicitud.NoReconocida, 40, ultimaAlertaHace) }, U(), Ahora);
            Assert.Equal(alerta ? 1 : 0, r.Count);
        }

        [Fact]
        public void Repetir_en_cero_alerta_en_cada_corrida()
        {
            Assert.Single(AlertasDeAtraso.Evaluar(new[] { S(EstadoDeLaSolicitud.NoReconocida, 40, 0.1) }, U(repetir: 0), Ahora));
        }

        // ================================================================== varias solicitudes
        [Fact]
        public void Devuelve_solo_las_atrasadas_en_el_orden_en_que_llegaron()
        {
            var a = S(EstadoDeLaSolicitud.NoReconocida, 30);
            var b = S(EstadoDeLaSolicitud.NoReconocida, 2);
            var c = S(EstadoDeLaSolicitud.EnProceso, 50, null, F(1, EstadoDeLaFila.Validada, validadaHace: 49));
            var r = AlertasDeAtraso.Evaluar(new[] { a, b, c }, U(), Ahora);
            Assert.Equal(new[] { a.Id, c.Id }, r.Select(x => x.SolicitudId));
            Assert.Equal("MPPP-00000123", r[0].Numero);
        }

        [Fact]
        public void Sin_solicitudes_devuelve_vacio()
        {
            Assert.Empty(AlertasDeAtraso.Evaluar(new SolicitudParaAtraso[0], U(), Ahora));
        }

        // ================================================================== el texto
        [Fact]
        public void El_detalle_dice_fila_en_singular_y_filas_en_plural()
        {
            Assert.Equal("1 fila sin digitar desde hace 26 h.",
                AlertasDeAtraso.Detalle(new[] { new SituacionAtrasada(SituacionDeAtraso.SinDigitar, 1, 26) }));
            Assert.Equal("3 filas sin aprobar, la más vieja desde hace 40 h.",
                AlertasDeAtraso.Detalle(new[] { new SituacionAtrasada(SituacionDeAtraso.SinAprobar, 3, 40) }));
        }
    }
}
