# Project 1 — trazabilidad vigente de Lección 09

Fecha: 12/12/2026 (UTC−04). Baseline: SRS v1.4.0 y **Lesson 09 v2.6.0**, Checkpoint y Verification and Validation. Rama `lesson-09`; base `04e22d15184231f13ab449bea4e27c2dfd24c945` más cambios locales sin commit. Ese SHA no identifica las modificaciones nuevas. No se adopta v2.7.0.

## Fuentes y límites de la evidencia

- [RTM existente](../RTM.MD): matriz completa heredada; se conservan sus requisitos, evidencia F1/F2/R1 y limitaciones. Este documento es su índice actualizado y el delta de L09, no una matriz competidora.
- [L04](lesson-04-traceability.md), [L03](lesson-03-traceability.md) y [L02](traceability.md): registros históricos conservados.
- [PR #2](https://github.com/andrielysmcarrerasrodriguez-sys/campus-events/pull/2), cabeza `04e22d1`: [CI remota 48929016575](https://github.com/andrielysmcarrerasrodriguez-sys/campus-events/actions/runs/48929016575), 166 ejecutadas/aprobadas, 0 fallidas/omitidas. Su checkout fue la fusión provisional `b9b9e662c8f62abd39d57c3a97e183cb8e3dd641`; no prueba estos cambios locales nuevos ni un despliegue.
- `LOCAL_L09_EVIDENCE` designa `../validation-evidence/lesson09-local-hardening-04e22d1/` desde la raíz del repositorio. Es evidencia privada fuera de Git; no es una variable configurada ni un archivo que deba aparecer en un clon.
- `baseline-error.trx`: 4 ejecutadas, 2 aprobadas y 2 fallidas. GET/POST directos a `/Home/Error` devolvían 200. Los fallos controlados reales ya devolvían 500 genérico. Se conserva el resultado fallido.
- `fixed-error.trx`: 4/4 aprobadas después de fijar explícitamente 500. GET/POST, acceso directo y fallo controlado en Production; SQL desechable, contenido genérico, no-cache y ausencia de diagnósticos en la respuesta.
- `targeted-hardening.trx` y `targeted-log-diagnostic.trx`: 8 PASS/2 FAIL en cada ejecución. La captura del 500 identificaba `/Home/Error`, perdiendo la ruta original. Se corrigió su captura tras routing y antes de la reejecución del handler, sin cambiar las aserciones del contrato.
- `targeted-hardening-verified.trx`: **10 ejecutadas, 10 PASS, 0 FAIL/SKIP**, build sin advertencias/errores. `targeted-hardening-verified-http-metadata-proof.json` y `targeted-hardening-verified-http-path-redaction.json`: GET 200, POST 429, GET 500; método, ruta canónica, estado final y duración presentes; marcadores sensibles ausentes. Los JSON de `account-default-budget` y `account-recovery-Login/Register` registran presupuesto, separación, rechazo sin escritura y recuperación.
- Suite final de los cambios nuevos: **176 ejecutadas, 176 aprobadas, 0 fallidas y 0 omitidas**, restore auditado y build Release exit 0 sin advertencias/errores. Se comprobaron por nombre los 166 casos heredados, todos presentes y aprobados, más 10 casos L09. `final-suite.trx` SHA-256 `A8950511624FF0D1B44EF211FAE1451593831E1AA07DC4631AB332F852B94FBA`; `final-suite-summary.json` contiene comandos, versiones resueltas y hashes de entradas. Catálogo SQL previo/posterior idéntico (8 bases); diario F2: 96 creadas/96 dispuestas. Los nuevos JSON `final-suite-http-metadata-proof.json`, `final-suite-http-path-redaction.json` y `final-suite-account-*.json` conservan la evidencia de seguridad/HTTP de la suite completa.

## Delta de requisitos y checkpoint

| Referencia | Implementación / comprobación | Estado y límite |
|---|---|---|
| NFR-SEC-005; AC-009 | `HomeController.Error`, vista compartida heredada y `ProductionErrorHttpTests` | PROBADO LOCAL: cuatro casos Production. No certifica error de una URL Azure. El filtro de fallo existe solo en el proyecto de pruebas. |
| NFR-SEC-004 | Configuración existente por secretos/entorno; HTTP sin cuerpos/cabeceras/query | PARCIAL: límites locales y datos ficticios comprobados; secretos y custodia reales de host pendientes. |
| AC-010 | Suite heredada HTTP/SQL más pruebas L09 | Base 166 PASS remota; suite final local: 176 ejecutadas, 176 aprobadas, 0 fallidas y 0 omitidas. No sustituir SQL por InMemory ni omitir casos. |
| AC-013 | README y documentos operativos enlazados | DOCUMENTADO LOCAL; validación por la estudiante y uso por otro operador pendientes. |
| AC-008; AC-012; UC-001–008 | Persistencia y recorridos desplegados | PENDIENTE: Azure, refresh/reinicio/redeploy y aceptación autenticada. |
| NFR-PER-001; NFR-COM-001–002; NFR-ACC-001–003 | Dataset de 500 Events/2.000 Registrations, dos navegadores, teclado y móvil | PARCIAL histórico; medición/cobertura completa de L09 NO EJECUTADA. |
| Checkpoint: abuso de cuentas | `AccountPostRateLimitOptions`, `AccountController`, `AccountRateLimitingHttpTests` | PROBADO LOCAL en los casos focalizados. Presupuesto por ruta/IP resuelta, GET libre, 429 con retry, recuperación y rechazo sin crear usuario; regresión completa final aprobada (final-suite.trx). |
| Checkpoint: metadatos HTTP | `Program`, `SafeHttpLoggingInterceptor`, `HttpMetadataLoggingTests` | PROBADO LOCAL: GET/429/500 y ausencia de datos ficticios enviados/servidos. Ruta original MVC canónica, valores de ruta y rutas desconocidas ocultos; no auditoría de todos los sinks ni host. |
| V&V: eventos de seguridad y fallo SQL | Captura de actor/acción/target/resultado/correlación en rechazo de roster y grant de rol; outage SQL aislado | PENDIENTE / NO EJECUTADO: la regresión HTTP/SQL y el logger HTTP no prueban esos registros de seguridad ni una pérdida real de conectividad. No se añade esa instrumentación en este lote acotado. |
| Checkpoint: privilegios y sesiones | [Production Readiness](Production-Readiness.md) | Inventario y responsables de seguimiento documentados; permisos, proxy, cookies y claves del host NO VERIFICADOS. |
| Checkpoint: operación y recuperación | [SOP](Operations-SOP.md), [runbook/playbook](Recovery-and-Incident-Response.md) | Procedimientos preparados. Restore, tabletop y respuesta a incidente NO EJECUTADOS. |
| Checkpoint: dependencias y artefacto | Restore auditado explícito; trazabilidad del ZIP CI anterior | Restore final auditado sin avisos reportados; inventario de paquetes resueltos conservado. ZIP local `CemsLesson09Local.zip`, SHA-256 `6A48206F002A92FA2650512C5886F4CBA924390E2426B19B103D8F57598D3B1A`. Manifiesto `local-source-manifest.json`, SHA-256 `627E9FE03064C811B65456CCA4739F2228DB4C01BFEDCA7B5B02B0C8905D0B9C`. `provenance-correction.json` conserva la corrección del digest LF frente a CRLF y los metadatos originales; el hash publicado corresponde a los bytes del manifiesto guardado. Está basado en 04e22d1 con cambios sin commit; no es un artefacto GitHub/CD de ese SHA. |

## Registro acotado de brechas

| Brecha | Tratamiento local / seguimiento |
|---|---|
| Error directo devolvía 200 | Corregido y comprobado con prueba Production. No se añade ruta de fallo a la aplicación. |
| POST de cuentas sin presupuesto | Política local de laboratorio 5/minuto por ruta/IP. Producción debe aprobar presupuesto, NAT/proxy y operación en múltiples instancias. |
| Registro HTTP inexistente | Allowlist explícita; captura del estado final; rutas sin valores aportados por clientes. Destino y retención Production pendientes. |
| Revisión de advisories NuGet | El restore inicial de este lote obtuvo HTTP OK del índice NuGet y de ambos archivos de vulnerabilidades; el final reutilizó el estado restaurado. Auditoría explícita `true/all/low` para ambos proyectos, 0 avisos reportados; versiones directas/transitivas en el resumen final. No hubo advisory ID/severidad que remediar en esa consulta; no es garantía futura. |
| Documentos operativos ausentes | Se reutilizan README/RTM y se añaden los documentos del checkpoint. |
| CI/README históricos desactualizados | Se distingue CI del candidato `04e22d1` de la validación de los cambios sin commit. |
| Free/privado frente al gate adicional de CD | La lectura previa comprobó GitHub Free, repositorio privado, sin `Production` ni variables/secretos de Actions. El YAML exige revisores, aunque la lección considera ese gate opcional. Resolver con autorización separada; YAML sin cambios en este lote. |
| Azure sin inventario accesible | La sesión institucional quedó en “Let's keep your account secure”. Suscripción, recursos, SKU, SQL gratuito, permisos y dominio siguen SIN ACCESO PARA VERIFICAR. |
| Hostname del smoke test | Comparar el dominio real de App Service con `https://<AZURE_WEBAPP_NAME>.azurewebsites.net/Events`; no se supone que coincidan. |
| Details Draft / Capstone | Se mantiene la decisión pendiente heredada. No se añade excepción de acceso a Draft. |

## Decisión de entrega

Solo se autorizan cambios y pruebas locales de este lote. Push, CI nueva en GitHub, fusión de PR, visibilidad, configuración de entornos/OIDC, recursos y despliegue siguen pendientes de autorización. La aceptación global no se declara completada.
