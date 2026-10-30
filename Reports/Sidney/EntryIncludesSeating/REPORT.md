# El permiso de entrada incluye sentarse

Verificado el 30 de octubre de 2026.

## Comportamiento

Un visitante admitido por House Security puede sentarse en los muebles habilitados para ello sin activar **Other house interactions**. Se conservan la interacción habitual con E, los asientos existentes y las animaciones de sentarse y levantarse.

Other sigue controlando las demás acciones. Decorate, Chores y Closet conservan sus permisos independientes. Desactivar Other no levanta al visitante ni impide que vuelva a sentarse. Quitarle el acceso a la casa sí termina la visita y lo expulsa, incluso si está sentado.

## Implementación

`SidHouseSecurity.Intercept` solicita autorización de entrada para `SidKind.Seat`. El servidor puede volver a comprobar ese permiso desde el interior solamente si el jugador ya tiene la pertenencia autorizada a esa misma casa y su posición está dentro de ella. La comprobación exterior de la puerta sigue aplicándose para entrar desde fuera. Esta consulta interior no renueva el periodo de gracia de entrada.

La actividad de sentarse queda asociada al permiso de entrada, por lo que los cambios de Other no la cancelan. Las comprobaciones de acceso, identidad, casa seleccionada y revocación permanecen activas. No se agregan permisos guardados, migraciones ni nuevos mensajes RPC.

## Resultados

- **1555 comprobaciones aprobadas, cero fallos**, con tres jugadores LAN y tres casas distintas.
- **138 pruebas de asientos aprobadas**, con sillas, sillones, ambos lugares del sofá y muebles en sala, cocina y dormitorio. **91** se realizaron con Other desactivado, incluyendo un visitante autorizado mediante Selected players.
- Dos visitantes permanecieron sentados al desactivar Other y pudieron levantarse y volver a sentarse con ese botón apagado. Las solicitudes de otras acciones siguieron siendo rechazadas cuando correspondía.
- Revocar la entrada expulsó correctamente a ambos visitantes y terminó su estado sentado.
- También aprobaron las visitas recíprocas, las pausas en puertas interiores, los modos de privacidad, los permisos de decoración y demás acciones, las restricciones de edición, la reconexión, la persistencia tras reiniciar y el acceso del dueño en Solo.
- Compilación correcta de los 196 archivos de ejecución, la configuración de ejecución para el editor y los 49 archivos del editor.

Las pruebas de amistad positiva usan la matriz del autorizador con datos sintéticos; las cuentas reales y Relay no forman parte de estas pruebas LAN aisladas. Los resultados por jugador y la compilación están en los archivos contiguos. Ejecución completa: `LocalToolData/HouseSecurity/run-20261030-082440`.

## Copia local de Windows

Se actualizó `Builds/Windows/SidneyHarbor_Data/Managed/Assembly-CSharp.dll` con la misma biblioteca compilada y procesada por Netcode que aprobó las pruebas. Su SHA-256 instalado coincide con el de la copia probada. Esta validación usó los recursos actuales de Windows y partidas temporales independientes; no requirió una compilación completa del editor Unity.

Respaldo anterior: `LocalToolData/HouseEntry/WindowsBackup-EntrySeating-20261030-083351/Assembly-CSharp.dll`. Las rutas y huellas de verificación están en `windows-runtime-update.json`.

Para repetir la suite con la copia de prueba:

```powershell
& Tools/test_house_security.ps1 -Exe LocalToolData/HouseEntry/Player/SidneyHarbor.exe
```
