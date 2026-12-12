# Production Readiness — CEMS L09 v2.6.0

Fecha: 12/12/2026. Base `04e22d1` más cambios locales sin commit. SRS: [RTM](../RTM.MD) y [Project1-Traceability](Project1-Traceability.md). Este registro operacional no convierte controles adicionales en nuevos requisitos SRS.

## Responsables y decisión

Seguimiento local: **Andrielys Carreras, estudiante/mantenedora**. El instructor debe designar el aprobador de release y los operadores de host, SQL/backup, seguridad/identidad y privacidad. No se atribuyen a la estudiante permisos institucionales que no se han comprobado.

**Decisión de Production: NO-GO.** Azure y sus autoridades no están verificados; no hay bootstrap Administrator aprobado ni ensayo de recuperación. GitHub Free/privado no satisface el gate adicional actual de `Production`. No se cambia ese gate en este lote.

## Inventario de configuración y custodia

| Nombre / activo | Fuente local | Fuente y propietario Production | Estado |
|---|---|---|---|
| `ConnectionStrings:DefaultConnection` / `ConnectionStrings__DefaultConnection` | Configuración local protegida; tests reemplazan por SQL propio | App Service, operador de host; credencial de runtime limitada | PENDIENTE: identidad, base, TLS `Encrypt=True;TrustServerCertificate=False`, rotación y acceso |
| `ASPNETCORE_ENVIRONMENT` | Tests L09 fuerzan `Production`; fixtures heredados usan `Testing` | App Service: `Production`, operador de host | Host NO VERIFICADO |
| `SeedAccounts:*` | Desarrollo solamente | No se despliegan credenciales de seed; autoridad de identidad | Bootstrap de Administrator PENDIENTE; no habilitar Development |
| `AccountRateLimit:PermitLimit` / `AccountRateLimit:Window` | Valores de laboratorio 5 y 00:01:00 | Mantenedora propone; operador/instructor aprueba según tráfico | Implementado local; presupuesto real, NAT y múltiples instancias pendientes |
| `Logging:LogLevel:Microsoft.AspNetCore.HttpLogging.HttpLoggingMiddleware` | Development/test: `Information` | Operador decide categoría, proveedor, acceso y retención | Host no configurado; valor global heredado no habilita esta categoría a Information |
| Zona horaria | Aplicación conserva `TimeProvider.System`; tests heredados fijan UTC−04 | Instructor define política; operador verifica reloj/zona del host | PENDIENTE; no se cambia la interpretación del dominio |
| Cookies Identity | Configuración heredada, login/logout probados | Host/seguridad: HTTPS, HttpOnly, SameSite, expiración y renovación | Revisión y persistencia desplegada PENDIENTES |
| Data Protection | Proveedor efímero solo en fixtures | Host/seguridad: claves persistentes, cifrado, permisos, rotación/backup | PENDIENTE; comprobar login tras reinicio y compartición si hay varias instancias |
| Proxy/TLS/firewall | No se confía en `X-Forwarded-For` arbitrario | Host/red: proxies conocidos, HTTPS Only, IP migradora y salidas App Service | PENDIENTE; no abrir SQL indiscriminadamente |
| OIDC y permisos Azure | Ninguna credencial nueva | Operador autorizado: identidad federada y permiso limitado a la Web App | PENDIENTE; sujeto real de `Production`, no adivinar formato ni usar client secret |

Los valores secretos, contraseñas, tokens, claves y datos de participantes nunca se copian aquí. Los nombres son un inventario, no prueba de que el activo exista.

## Matriz de autoridades

| Autoridad | Responsabilidad | Límite y evidencia pendiente |
|---|---|---|
| Runtime SQL CEMS | Queries y escrituras EF/Identity necesarias | Sin `db_owner`, DDL ni administración; comprobar permisos con los flujos reales |
| Operador migrador | Aplicar script EF revisado al destino aprobado | Credencial distinta de runtime; aprobación, historial, backup y recuperación previos |
| DBA/administrador SQL | Provisionar accesos, backup y restore | No usar su cuenta como conexión de la Web App |
| Autoridad de identidad/seguridad | Aprobar Administrator, gobernar roles y sesiones | Procedimiento inicial y recuperación pendientes; rol web no equivale a DBA |
| Propietario de datos/privacidad | Autorizar acceso, retención y comunicación de incidentes | Designación y política institucional pendientes |
| Identidad GitHub→Azure | Desplegar el artefacto aprobado | Acceso al App Service previsto; no autoridad SQL ni Owner de suscripción por conveniencia |

## Controles y evidencia

`LOCAL_L09_EVIDENCE` se define en [Project1-Traceability](Project1-Traceability.md); contiene logs/TRX privados fuera de Git. Cada prueba usa SQL Server LocalDB con base propia y configuración de host aislada.

| Control | Propietario de seguimiento | Evidencia / decisión actual | Seguimiento |
|---|---|---|---|
| OPS-ACCOUNT | Mantenedora; aprobador de abuso: instructor/host pendiente | VERIFIED local focalizado: `targeted-hardening-verified.trx` y JSON account; 5/min/ruta/IP, GET libre, 429/Retry-After, recuperación y rechazo sin escritura. Suite final aprobada: 176 ejecutadas, 176 aprobadas, 0 fallidas y 0 omitidas | Aprobar límite Production; revisar NAT, proxies y límites por instancia |
| OPS-HTTP-LOG | Mantenedora local; operador de host pendiente | VERIFIED local focalizado: `targeted-hardening-verified-http-metadata-proof.json` y `http-path-redaction.json`. GET/429/500, Method/Path/StatusCode/Duration y ausencia de los secretos ficticios probados | Host debe aprobar proveedor/destino, lectores, retención, protección y eliminación; no verificado en Azure |
| OPS-PRIV | Instructor designa operadores SQL/identidad | Matriz documentada; privilegios reales NO VERIFICADOS | Probar runtime limitado y migrador separado en destino aprobado |
| OPS-SECRETS | Operador host/seguridad pendiente | Seeds siguen Development-only; claves/cookies/proxy Production NO VERIFICADOS | Inventario privado, rotación, HTTPS y prueba de sesiones/reinicio |
| OPS-DATA | Mantenedora; propietario institucional pendiente | PARTIAL: inventario inferior; roster SQL ficticio realmente servido y ausente del HTTP log en la prueba focalizada | Seguridad de todos los demás sinks y auditoría de acciones privilegiadas pendientes |
| OPS-SUPPLY | Mantenedora; aprobador release pendiente | Base CI 166 PASS; restore auditado del lote inicial exit 0. Final: 176 ejecutadas, 176 aprobadas, 0 fallidas y 0 omitidas; restore auditado/build/publish exit 0. `local-release-metadata.json` identifica el ZIP y su SHA-256; manifiesto de código sin commit conservado | Registrar manifiesto del código sin commit, feeds, avisos, hash y validación final |
| OPS-RECOVERY | Instructor designa DBA/operaciones/seguridad | [SOP](Operations-SOP.md) y [runbook/playbook](Recovery-and-Incident-Response.md) preparados | Ensayos, RPO/RTO, custodios y aprobación NO VERIFICADOS |

Se mantiene `PasswordSignInAsync(..., lockoutOnFailure: false)`: este lote no introduce bloqueo por cuenta ni cambia MFA, confirmación o recuperación. El rechazo del limiter no es un fallo de password. La elección heredada queda explícita; una política distinta requiere revisión y pruebas propias. La clave de partición no usa email ni cabeceras reenviadas aportadas por el cliente. Los tests antiguos tienen presupuesto propio amplio para aislar sus contratos; los L09 ejecutan el presupuesto real y ventanas cortas explícitas.

## Inventario de datos y límites de redacción

| Datos | Uso / acceso legítimo | Decisión pendiente |
|---|---|---|
| DisplayName/email de cuentas | Identity y vistas autorizadas | Propietario aprueba retención y acceso; no cuerpos ni rosters en HTTP logs |
| Password hash, cookies, antiforgery, claves | Autenticación y protección de formularios | No exportar; custodia/rotación de host pendientes |
| Registrations, IDs y fechas | Cupo, participación propia, roster autorizado | El log HTTP oculta valores de ruta; registros de negocio conservan sus controles |
| Event/Category/owner IDs | Catálogo y operaciones según rol/ownership | No ampliar acceso por la instrumentación |
| Logs SQL, de excepciones e infraestructura | Diagnóstico restringido | Auditoría y retención aparte: la prueba HTTP no certifica otros proveedores |
| Backups/evidencia/video | Recuperación y evaluación | Ubicación privada, permisos, retención y eliminación institucional pendientes |

La captura de prueba filtra exactamente `Microsoft.AspNetCore.HttpLogging.HttpLoggingMiddleware`. Debe existir al menos un registro positivo antes de afirmar redacción. Se contrastan valores ficticios realmente enviados (password, cookies, token válido, query, cabecera), un roster real de la base desechable y un fallo controlado. No se publica un endpoint de logs. Los mensajes de excepción de los ensayos contienen solo marcadores ficticios; los logs técnicos completos quedan fuera de Git.

## Azure y GitHub pendientes

La lectura previa verificó GitHub Free, repositorio privado, ningún entorno `Production` y listas vacías de secretos/variables de Actions. Azure quedó en el alta de otra forma de verificación institucional: suscripción, inventario, F1/.NET 10/SQL gratuito, RBAC y dominio NO VERIFICADOS. El hostname del smoke test debe compararse con el real. Se preservan los workflows existentes, el PR #2 y la autorización separada para configuración/fusión/despliegue.
