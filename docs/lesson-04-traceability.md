# CEMS Lesson 4 — Working Traceability Evidence

Fecha de reconciliación y observación: 09/12/2026, UTC−04. Alcance: Lesson 04 v4.1.17 y SRS v1.4.0; sin ampliar a L05–L09.

Base: solución interna `CampusEvents.slnx`, rama `lesson-03`, HEAD `84157baf1225a0f2e2661492cd57535cc46b86d8`, sin upstream. Se conservan los commits locales `925f268` y `84157ba`. L04 permanece en cambios sin commit; este HEAD identifica la base, no un commit de L04. No se hizo staging, commit ni publicación.

## Evidencia recuperada y vigente

Archivo privado de evidencia fuera del repositorio: `EVIDENCE_ROOT` (alias portable definido en README; no es una carpeta del clone).

- `AUDIT-01B-TestResults/AUDIT-01B.trx`: 01/12/2026, 17/17 PASS.
- `L04-IMPLEMENT-Evidence/L04-IMPLEMENT-01.trx`: 01/12/2026, 54/54 PASS. Confirma que L04 se implementó después de AUDIT-01B.
- `FULLSTACK-01A-Evidence-2026-12-09/FULLSTACK-01A.trx`: 09/12/2026, 20:58–21:01 UTC−04; **54 ejecutadas, 54 aprobadas, 0 fallidas, 0 omitidas**. SHA-256: `6C1B28C7BD38FF9BB44F5D5469DAC324913B930A42C54166645674A0ADC33CA5`.
- Composición: 14 casos de `EventsControllerTests`, 3 de `EventsHttpTests`, 20 de `AuthenticationHttpTests`, 16 de `IdentitySeedTests` y 1 de `IdentityMigrationTests`. Las 17 anteriores siguen presentes y pasan.
- Los 91 archivos de la base de FULLSTACK-01A coincidían por hash al iniciar FULLSTACK-01B; código, paquetes y fixtures no se editaron. Se reutilizó la suite vigente, sin repetirla por esta adición documental.

Comandos de la solución interna, registrados con exit code 0:

```text
dotnet restore CampusEvents.slnx
dotnet build CampusEvents.slnx --no-restore
dotnet test CampusEvents.slnx --no-build --no-restore --logger "trx;LogFileName=FULLSTACK-01A.trx" --results-directory "EVIDENCE_ROOT\FULLSTACK-01A-Evidence-2026-12-09"
```

Build: 0 errores y 0 advertencias. SDK 10.0.405 / runtime 10.0.16 / net10.0. Logs y JSON de comandos: `restore`, `build`, `test` y `test-summary` dentro del directorio FULLSTACK-01A de evidencia.

## Trazabilidad del alcance L04

Los nombres siguientes corresponden a pruebas realmente aprobadas; TESTED se limita al escenario indicado.

| Referencia SRS | Implementación y comprobación | Resultado |
|---|---|---|
| UC-002, FR-ACC-001–002 | Register / Identity; `Registration_ConfirmsCreationWithoutSigningInOrGrantingRoles`, `DuplicateEmail_RejectsSecondAccountIgnoringCase`, `InvalidRegistration_PreservesSafeInputAndCreatesNoUser` | TESTED: cuenta única, validación y persistencia, sin autologin ni elevación de roles. Confirmación visible también observada en navegador. |
| FR-ACC-003–004 | Login / SignInManager; `RealLoginCookie_AllRolesReachParticipantAndSeeOwnEncodedIdentity`, `UnknownEmailAndWrongPassword_ShowSameGenericMessageAndRemainAnonymous` | TESTED: cookie real, credenciales válidas y error genérico. No se distingue cuenta inexistente de contraseña incorrecta. |
| FR-ACC-005, NFR-SEC-003 | Logout POST; `Logout_RejectsGetAndMissingTokenThenEndsSessionOnValidPost`, `AccountPost_WithoutAntiforgeryIsRejectedWithoutCreatingUser` | TESTED: token obligatorio, rechazo sin cambios y sesión terminada. Logout observado en navegador. |
| FR-ACC-006–007, BR-AUT-001 | Participant y ReturnUrl; `AnonymousParticipant_RedirectsToLoginWithLocalReturnUrl`, `ExternalReturnUrl_FallsBackToLocalCatalog`, casos de cookie real | TESTED: challenge anónimo, retorno local y rechazo de destinos externos. Participant no exige un nuevo rol Participant. |
| BR-AUT-003–004, NFR-SEC-001 | Configuración Identity, roles y `OrganizerBoundary_UsesRealRoleAndFinalAccessible403` | TESTED: usuario ordinario denegado con respuesta final 403; Organizer autorizado en Manage. Ambos resultados visuales observados. No acredita todo el ownership de L05–L08. |
| NFR-SEC-002–004, SRS §9.3 | Identity administra hash de password; antiforgery; `IdentitySeedTests` | TESTED: configuración/conflictos antes de provisionar, seed solo Development, sin elevar cuentas por coincidencias de email, sin reemplazar IDs/contraseñas existentes ni duplicar membresías. No certifica secretos o TLS del despliegue. |
| NFR-SEC-005, NFR-USA-002 | Feedback de validación y AccessDenied; pruebas HTTP de error genérico y formulario inválido | TESTED en esos escenarios. No se incorporan contraseñas reales a esta evidencia. |
| NFR-ACC-001–003, NFR-COM-002 | Labels/antiforgery comprobados por `AccountForms_RenderAssociatedLabelsAndAntiforgery`; navegación y formularios observados en navegador | Verificación local parcial de accesibilidad: teclado/foco visible, etiquetas y disposición estrecha/amplia. No es una auditoría WCAG completa ni prueba de todos los navegadores. |
| AC-002, AC-010 | Suite de 54 casos y observaciones visuales L04 | Evidencia del tramo de cuentas/acceso. No equivale a aceptación global UC-001–UC-008 o de producción. |

## Continuidad e aislamiento SQL

`PopulatedLegacyCatalog_UpgradesAndSeedsWithoutChangingIdsOwnersOrEventData` aprobó la actualización de una base nueva detenida en el esquema pre-Identity y poblada con datos sintéticos representativos. Comprueba IDs de usuarios, `Events.OrganizerId` y datos de eventos antes/después. No se ejecutaron migraciones sobre bases personales ni se afirma haber validado todo su contenido.

Los fixtures usan SQL real, `master`, nombres propios `CemsL02Test_<GUID>`, sin AttachDBFilename y sin override `CEMS_TEST_SQLSERVER`. Solo disponen de su base recién creada. WebApplicationFactory usa Testing, cookies/Identity/antiforgery reales y DataProtection efímera. La suite está serializada por `AssemblyInfo.cs`.

## Observaciones visuales nuevas — FULLSTACK-01B

09/12/2026, 21:26–21:30 UTC−04; navegador integrado, host Testing y nueva base SQL propia. Se reutilizó el harness `L04-IMPLEMENT-Evidence/BrowserInspection` sin editar su código; su build con `--no-restore` terminó con exit 0 y 0 errores/advertencias.

- Anónimo: `/Participant` mostró Login con `ReturnUrl=%2FParticipant`.
- Login: recorrido Email → Password → botón con Tab, foco visible y envío con Enter. Participant mostró `Signed in as` para el usuario ordinario.
- Usuario sin Organizer: explicación Access denied y enlace de retorno. El código final HTTP 403 se acredita con la prueba automatizada; no se capturó una medición de red del navegador.
- Registro: recorrido de los cuatro campos con teclado y envío con Enter. Se mostró `Account created. Sign in to continue.` junto a navegación anónima Register/Login.
- Móvil 375×812: Login y Register legibles; Register con `scrollWidth == innerWidth == 375`. Logout utilizable desde la navegación estrecha.
- Escritorio 1280×900: Register legible, `scrollWidth == innerWidth == 1280`.
- Organizer: navegación con rol y acceso a `Manage My Events`. No se crearon/modificaron eventos ni se aceptaron flujos de otras lecciones.

Una interrupción de sincronización al cambiar el ancho se recuperó con la API documentada del mismo navegador. El viewport se restauró y la pestaña se cerró. Host terminado con exit 0, base propia dispuesta y catálogo SQL previo/posterior idéntico: 7 bases y ninguna base temporal nueva remanente. La base temporal que ya existía desde el 01/12 se conservó.

Evidencias externas: `L04-IMPLEMENT-Evidence/FULLSTACK-01B-browser-observations.json`, `FULLSTACK-01B-browser-build.log`, `FULLSTACK-01B-browser-host.log`, `FULLSTACK-01B-browser-host-result.json` y `FULLSTACK-01B-browser-sql-before.json` / `FULLSTACK-01B-browser-sql-after.json`. Las capturas y árboles de interfaz se observaron en esta sesión; no se guardaron PNG locales. El host local HTTP avisó que no tenía puerto de redirección HTTPS; esta sesión no acredita TLS/hosting de producción.

## Límites y continuidad

Estado histórico al 09/12: la usuaria indicó que la política académica de IA/Codex seguía sin conocerse y autorizó verificaciones/documentación sin cambios de código. **No hay una corrección de código L04 demostrada pendiente de aplicar.** En ese momento, las ediciones posteriores de controladores, vistas, configuración, seed o pruebas quedaron condicionadas a esa confirmación. La documentación y estas comprobaciones no quedaron bloqueadas por IA.

Se conservan los respaldos, archivos previos y la RTM externa de AUDIT-01. Esta adición registra L04 sin sobrescribir dicha RTM. La aceptación académica/política de IA, aceptación desplegada y cierre completo del proyecto no se declaran aprobados. L05–L09, CI/CD, recursos, secretos de producción y despliegue requieren alcance y autorización separados. Plazo operativo indicado por la usuaria: viernes 11/12/2026; hora oficial de Blackboard no verificada.
Actualización de continuidad, 10/12: la estudiante informó la explicación presencial del profesor sobre IA y autorizó F1/D1, F2 y la preparación local R1. Se registra como testimonio de la estudiante, no como permiso escrito independiente. Este registro L04 conserva sus resultados históricos; la evidencia posterior y sus límites se concilian en RTM.MD.
