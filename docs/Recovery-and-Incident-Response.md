# Recuperación e incidentes — CEMS L09 v2.6.0

Preparado el 12/12/2026. Procedimiento y escenario hipotético; no se ejecutó backup, restore ni tabletop institucional. Seguimiento: Andrielys Carreras; DBA, operador de host, autoridad de identidad/seguridad y propietario de privacidad: pendientes de designación por el instructor. [SOP](Operations-SOP.md), [Readiness](Production-Readiness.md).

## Runbook: 500, SQL inaccesible, esquema o catálogo indisponible

1. Registrar síntoma, hora/zona, entorno/URL, estado HTTP y referencia segura de la página. Preservar logs restringidos y el run de release; no publicar cuerpos, rosters, tokens ni cadenas de conexión.
2. Confirmar servicio/estado del host, commit/ZIP/digest activo y dominio real. Consultar logs de startup/error con permiso de lectura, sin revelar valores de configuración.
3. Confirmar identidad del servidor/base y entorno esperado. Comparar esquema e `__EFMigrationsHistory` con el release; comprobar conectividad y firewall específico con el operador de red.
4. Si falla runtime SQL, comprobar su identidad limitada y cambios recientes con el DBA. No sustituirla por una credencial administradora ni ejecutar migraciones desde una petición web.
5. Clasificar el fallo: aplicación, configuración, red, cuota/auto-pausa SQL, esquema o datos. No tratar 429/403/404 como avería inesperada. Establecer responsable y decisión autorizada antes de mutar.
6. Si solo falla el binario y el esquema sigue compatible, el aprobador puede autorizar redeploy del artefacto previo identificado por hash. Conservar el estado previo y verificar de nuevo los flujos/persistencia.

## Restore aislado y retorno al servicio

El DBA selecciona y verifica backup, recuperación esperada, destino **nuevo y separado**, permisos y custodia. La aprobación debe identificar el punto de recuperación, entorno, alcance y ausencia de impacto en datos reales. Restaurar con el cliente/procedimiento admitido por el host. No sobrescribir bases existentes ni eliminar bases por coincidir con un prefijo.

Sobre la copia restaurada, comprobar Events/owners/Category, Registrations/cupo/duplicados, IDs y roles Identity, relaciones y `__EFMigrationsHistory` frente al inventario esperado. Registrar cantidades y resultados con datos ficticios/redactados; comprobar login/ownership y recorridos HTTP. Un fallo de comparación requiere escalamiento y preservación, no reset.

El retorno al destino real requiere otra decisión autorizada, revisión de compatibilidad/esquema, configuración y validación posterior. **RPO y RTO: pendientes de decisión institucional**; no se inventan valores ni garantías de Free F1/SQL gratuito.

## Playbook: uso sospechoso de una cuenta Administrator

Escenario hipotético: una cuenta Administrator se concede Organizer y accede a un roster ajeno. La combinación de roles permite ciertas lecturas conforme al contrato actual; su carácter sospechoso depende de la política y aprobación institucional, no de modificar esas reglas silenciosamente.

1. **Detectar:** preservar hora, actor/target IDs resueltos por servidor, acción/resultado, referencia y origen de la alerta. No copiar el roster completo. El HTTP logger no sustituye un registro de acciones privilegiadas.
2. **Escalar:** la autoridad de identidad/seguridad determina si hubo abuso; el propietario de datos decide el tratamiento de una posible exposición. No inventar destinatarios o plazos de notificación.
3. **Contener con aprobación:** el operador autorizado decide restricción/revocación de membresías, invalidación de sesiones y suspensión de promoción. El desarrollador no se atribuye autoridad por tener acceso al código.
4. **Investigar:** contrastar autorizaciones, membresías y sesiones, cambios de despliegue/SQL, integridad y custodia de logs. No registrar un rechazo como si hubiera sido una mutación exitosa.
5. **Credenciales/claves:** propietario competente decide reset/rotación/revocación, preservando evidencia y recuperación; no sustituir MFA ni cambiar claves durante una revisión de solo lectura.
6. **Recuperar y revisar:** revalidar roles/ownership/roster con datos desechables, cerrar decisiones de privacidad/retención, registrar acciones y mejoras aprobadas. Conservar límites de autoridad independientes.

## Registro de ensayos

| Escenario | Ejecución | Evidencia / siguiente acción |
|---|---|---|
| Fallo HTTP controlado en Production local | Pruebas automatizadas, filtro solo de test | TRX del lote; no equivale a pérdida de SQL, restore ni respuesta institucional |
| Backup y restore a base separada | NO EJECUTADO | Instructor/DBA debe autorizar destino, backup y verificación |
| Tabletop de outage y promoción/rollback | NO EJECUTADO | Designar participantes y registrar decisiones/observaciones |
| Tabletop de cuenta Administrator/privacidad | NO EJECUTADO | Autoridad de identidad y datos debe aprobar política y participantes |

Guardar un futuro ensayo con fecha, participantes, entorno, punto de recuperación, acciones autorizadas, observaciones reales y pendientes. No completar esta tabla con resultados esperados como si fueran observados.
