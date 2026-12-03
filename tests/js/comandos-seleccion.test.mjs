// Bug 2026-12-03: con una seleccion mixta, las acciones de Fila mandaban el cambio a TODAS las filas, tambien a las que
// ya estaban en un estado terminal. Ahora el comando lee el estado actual y solo toca las que admiten la accion.
//
//     node --test "tests/js/*.test.mjs"
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import vm from "node:vm";

const FUENTE = readFileSync(fileURLToPath(new URL("../../recursos/js/comandos.js", import.meta.url)), "utf8");

const EJECUTIVO = "SR - MPPP - Ejecutivo";
const SUPERVISOR = "SR - MPPP - Supervisor";
const E = { VALIDADA: 159460003, DIGITADA: 159460004, APROBADA: 159460005, RECHAZADA: 159460006, ANULADA: 159460007 };

/** `estados`: { id: estado }. Devuelve los comandos y el registro de lo que hicieron. */
function cargar(estados, { rol = EJECUTIVO, falla = false, confirma = true } = {}) {
  const log = { cambios: [], alertas: [], confirmaciones: [], consultas: [], motivosPedidos: 0 };
  const Xrm = {
    Utility: {
      getGlobalContext: () => ({ userSettings: { languageId: 3082, roles: { getAll: () => [{ name: rol }] } } }),
      showProgressIndicator() {},
      closeProgressIndicator() {},
    },
    WebApi: {
      retrieveMultipleRecords(tabla, opciones) {
        log.consultas.push(opciones);
        if (falla) return Promise.reject(new Error("sin red"));
        const entities = Object.entries(estados)
          .filter(([id]) => opciones.includes(id))
          .map(([id, estado]) => ({ sanic_mppp_tbl_filaid: id, sanic_estado: estado }));
        return Promise.resolve({ entities });
      },
      updateRecord(tabla, id, cambio) { log.cambios.push({ id, cambio }); return Promise.resolve({}); },
      retrieveRecord: () => Promise.resolve({ sanic_motivo: "porque si" }),
      deleteRecord: () => Promise.resolve({}),
    },
    Navigation: {
      openAlertDialog(o) { log.alertas.push(o.text); return Promise.resolve(); },
      openConfirmDialog(o) { log.confirmaciones.push(o.text); return Promise.resolve({ confirmed: confirma }); },
      openForm() { log.motivosPedidos++; return Promise.resolve({ savedEntityReference: [{ id: "m1" }] }); },
    },
  };
  const contexto = { Xrm };
  vm.createContext(contexto);
  vm.runInContext(FUENTE + "\n;globalThis.__C = Sanic.Mppp.Comandos;", contexto);
  return { C: contexto.__C, log };
}

const MIXTA = { "aaaa-1": E.ANULADA, "bbbb-2": E.RECHAZADA, "cccc-3": E.VALIDADA };
const IDS = ["{AAAA-1}", "{BBBB-2}", "{CCCC-3}"];
const tocadas = (log) => log.cambios.map((c) => c.id.toLowerCase());

test("Digitada solo toca la Validada de una seleccion con terminales", async () => {
  const { C, log } = cargar(MIXTA);
  await C.digitada(IDS, null);
  assert.deepEqual(tocadas(log), ["cccc-3"]);
  assert.match(log.confirmaciones[0], /1 fila/);
  assert.match(log.confirmaciones[0], /omiten 2/);
  assert.match(log.alertas.at(-1), /omiti.*2/i);
});

test("si ninguna admite la accion no se confirma ni se cambia nada", async () => {
  const { C, log } = cargar({ "aaaa-1": E.ANULADA, "bbbb-2": E.APROBADA });
  await C.digitada(["aaaa-1", "bbbb-2"], null);
  assert.equal(log.cambios.length, 0);
  assert.equal(log.confirmaciones.length, 0);
  assert.equal(log.alertas.length, 1);
});

test("si no se pueden leer los estados no se cambia nada", async () => {
  const { C, log } = cargar(MIXTA, { falla: true });
  await C.digitada(IDS, null);
  assert.equal(log.cambios.length, 0);
  assert.match(log.alertas[0], /sin red/);
});

test("sin omitidas el dialogo no habla de omitidas", async () => {
  const { C, log } = cargar({ "cccc-3": E.VALIDADA });
  await C.digitada(["cccc-3"], null);
  assert.deepEqual(tocadas(log), ["cccc-3"]);
  assert.doesNotMatch(log.confirmaciones[0] + log.alertas.at(-1), /omit/i);
});

test("Aprobar y Devolver solo tocan las Digitada", async () => {
  for (const accion of ["aprobar", "devolver"]) {
    const { C, log } = cargar({ "aaaa-1": E.VALIDADA, "bbbb-2": E.DIGITADA }, { rol: SUPERVISOR });
    await C[accion](["aaaa-1", "bbbb-2"], null);
    assert.deepEqual(tocadas(log), ["bbbb-2"], accion);
  }
});

test("Anular y Rechazada en AS400 del Ejecutivo tocan Validada y Digitada", async () => {
  for (const accion of ["anular", "rechazadaAs400"]) {
    const { C, log } = cargar({ "aaaa-1": E.VALIDADA, "bbbb-2": E.DIGITADA, "cccc-3": E.ANULADA });
    await C[accion](IDS, null);
    assert.deepEqual(tocadas(log), ["aaaa-1", "bbbb-2"], accion);
  }
});

test("Rechazada en AS400 del Supervisor toca solo las Digitada (DN-12)", async () => {
  const { C, log } = cargar({ "aaaa-1": E.VALIDADA, "bbbb-2": E.DIGITADA }, { rol: SUPERVISOR });
  await C.rechazadaAs400(["aaaa-1", "bbbb-2"], null);
  assert.deepEqual(tocadas(log), ["bbbb-2"]);
});

test("con motivo: si se omiten filas se avisa ANTES de pedirlo, y cancelar no cambia nada", async () => {
  const { C, log } = cargar(MIXTA, { confirma: false });
  await C.anular(IDS, null);
  assert.match(log.confirmaciones[0], /omiten 2/);
  assert.equal(log.motivosPedidos, 0);
  assert.equal(log.cambios.length, 0);
});

test("con motivo: si ninguna admite no se pide el motivo", async () => {
  const { C, log } = cargar({ "aaaa-1": E.ANULADA });
  await C.anular(["aaaa-1"], null);
  assert.equal(log.motivosPedidos, 0);
  assert.equal(log.cambios.length, 0);
});

test("una seleccion grande se consulta en tandas y no pierde ninguna", async () => {
  const estados = Object.fromEntries(Array.from({ length: 60 }, (_, i) => [`fila-${String(i).padStart(3, "0")}`, E.VALIDADA]));
  const { C, log } = cargar(estados);
  await C.digitada(Object.keys(estados), null);
  assert.equal(log.consultas.length, 3);
  assert.equal(log.cambios.length, 60);
});
