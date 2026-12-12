# Operations SOP — CEMS L09 v2.6.0

Procedimiento preparado el 12/12/2026; no ejecutado sobre Azure ni sobre datos reales. Responsable de seguimiento local: Andrielys Carreras. Aprobador, operador de host, migrador y custodio de backup: **pendientes de designación por el instructor**. [Readiness y autoridades](Production-Readiness.md), [trazabilidad](Project1-Traceability.md).

## 1. Aprobar

1. Obtener autorización concreta de release, destino, ventana, operadores y plan de recuperación. Confirmar qué actividades requieren aprobación separada.
2. Identificar commit/árbol revisado, resultado de CI y ZIP/SHA-256. El trabajo sin commit basado en `04e22d1` no es un release remoto de ese SHA.
3. Resolver los pendientes NO-GO de Readiness. El PR #2 y el gate Free/privado no se resuelven automáticamente con una CI verde.

## 2. Preflight sin mutaciones

- Confirmar tenant, suscripción Azure for Students completa y activa, región y coste aprobado; ofertas genuinas Windows F1 y SQL gratuito con pausa al agotarse. Si no están disponibles, elevar al instructor antes de crear una alternativa.
- Inventariar grupo, Web App, plan, servidor SQL, base, identidades y **dominio predeterminado real**. Comparar hostname con el smoke test actual.
- Verificar runtime ASP.NET Core .NET 10 parcheado (la revisión anterior requiere 10.0.16 o parche posterior adecuado); SDK y runtime son activos distintos.
- Verificar `ASPNETCORE_ENVIRONMENT=Production`, conexión SQL runtime limitada con TLS, firewall restringido, claves Data Protection persistentes y cookies/proxy según la política aprobada.
- Comparar esquema e historial EF con las migraciones incluidas. Confirmar backup/punto de recuperación, DBA autorizado y restore aislado disponible.
- Verificar Actions permitidas, OIDC real y RBAC exclusivo de la Web App; no introducir credenciales SQL en GitHub. En el YAML actual, la federación corresponde a `Production` y su sujeto real, que puede incluir IDs inmutables.
- Verificar `Production`: revisores, autoaprobación impedida, bypass administrativo desactivado y única regla Branch `main`; verificar que el token de preflight pueda leer esas reglas. Este gate adicional es obligatorio en la copia actual y opcional en la lección; cualquier adaptación requiere autorización.
- Comprobar nombres de secretos `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID` y variable `AZURE_WEBAPP_NAME`. `CEMS_DEPLOY_ENABLED` debe ser de repositorio/organización porque el preflight no declara entorno. Dejarla desactivada hasta autorizar CD.

## 3. Cambio autorizado

Desde la **raíz plana** que contiene `CampusEvents.slnx`, antes de usar EF confirmar `dotnet --version` y `dotnet ef --version`. Generar para revisión un script idempotente, con salida privada fuera de Git:

```powershell
dotnet ef migrations script --idempotent --project .\CampusEvents.csproj --startup-project .\CampusEvents.csproj --output "<archivo privado aprobado>"
```

El comando es un procedimiento, no evidencia de ejecución en este lote. Aplicar el script revisado solo tras autorización, confirmación de base/`__EFMigrationsHistory` y recuperación, mediante el migrador aprobado. La aplicación y el job de despliegue **no ejecutan migraciones Production**. No resetear ni sembrar datos para aparentar éxito.

Proveer por procedimiento aprobado el Administrator inicial de CEMS. Conservar la separación entre runtime SQL, migrador, DBA, autoridad de identidad y despliegue OIDC. No activar el seed Development en Production.

Después de autorizar y fusionar el candidato en `main`, el workflow de CD debe existir allí. El disparador real de esta copia es manual: **Actions → CEMS Azure Deploy → Run workflow**, rama `main`, entorno `Production`, `deploy=true` y variable habilitadora `true` solo durante una release autorizada. Fusionar o pasar CI no lo dispara.

El workflow vuelve a ejecutar CI en el mismo run, compara SHA/manifiesto/hash, exige el gate/aprobación y despliega ese ZIP. No intercambiarlo por un ZIP local ni por el artefacto de una fusión provisional anterior del PR. Si Deployment Center genera otra pipeline sin tests CEMS, detener la promoción hasta revisar su desactivación autorizada.

## 4. Verificación

1. Confirmar startup y HTTPS `/Events` sobre el dominio real, sin exponer configuración en diagnósticos.
2. Con datos desechables aprobados: catálogo/filtros/10–25–50, crear cuenta/login, inscripción/cupo/duplicado, cancelación y ownership.
3. Comprobar roster con Organizer y owner o la excepción Organizer+Administrator; Administrator solo no obtiene acceso por esa ruta. Verificar administración de categorías/roles y cancelación autorizada.
4. Confirmar 403/404/400 y rechazos de negocio, 429 y 500 genérico según su contrato; no convertir negativas esperadas en 500.
5. Comprobar persistencia tras refresh, nueva sesión y reinicio/redeploy normal, incluida sesión/Data Protection. No destruir la base para repetir la demostración.
6. Registrar URL, commit desplegado, run CI/CD, digest ZIP, esquema, entorno, operador y observaciones en la trazabilidad. No marcar Accepted solo por `/Events` 200.

## 5. Responder ante fallo

Detener la promoción; conservar estado, IDs de correlación, run y logs restringidos. Confirmar artefacto, target, esquema, configuración y red con mínimos privilegios. No abrir SQL globalmente ni cambiar TLS para resolver un error. El operador decide redeploy/rollback compatible o escalamiento según [runbook](Recovery-and-Incident-Response.md).

Un rollback binario no restaura filas ni revierte automáticamente una migración. El DBA debe aprobar una recuperación de datos; ensayar en una base separada antes de cualquier acción sobre el destino real.

## Registro de ejecución

| Actividad | Estado |
|---|---|
| Pruebas locales Production/SQL de este lote | Consultar evidencia real en Project1-Traceability; no son un despliegue |
| Aplicación de migraciones Azure, promoción, HTTPS y persistencia desplegada | NO EJECUTADO |
| Ensayo SOP por otro operador y aprobación de release | NO EJECUTADO / PENDIENTE |
