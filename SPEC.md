# Especificación de WinMedic

Describe qué tiene que hacer la app y cómo debe comportarse. Corresponde a la versión 1.0.0.

> Los requisitos se fueron definiendo durante el desarrollo, en conversación con Claude, que escribió el código. Este documento los reúne. A partir de aquí, los cambios de comportamiento se anotan primero en este archivo.

## Objetivo

Encontrar qué le pasa a un PC con Windows, explicarlo y aplicar los cambios que elija el usuario, con la posibilidad de deshacerlos.

**Para quién:** cualquier persona con Windows 10 u 11 de 64 bits.

## Principios

1. **Primero diagnosticar.** La app solo propone arreglar lo que ha encontrado en ese PC.
2. **Nada cambia sin confirmarlo.** Antes de cada cambio enseña qué va a hacer.
3. **Los ajustes se pueden deshacer.** Antes de cambiar un valor se guarda el anterior.
4. **No debilita la seguridad.** No desactiva Defender, el cortafuegos, Windows Update ni UAC.
5. **No recoge ni envía datos del usuario.**

## Requisitos

### Diagnóstico

- **D1.** Revisa el PC al abrirse, sin pulsar nada, y muestra solo lo que conviene arreglar.
- **D2.** Cada problema tiene su botón, y «Arreglar todo» los resuelve juntos después de confirmarlo.
- **D3.** También revisa la red (wifi, latencia, pérdida de paquetes y DNS). La prueba de descarga, que tarda más, solo se hace cuando el usuario la pide.
- **D4.** Muestra el estado de las protecciones de Windows.

### Optimización

- **O1.** Ofrece los ajustes del catálogo con casillas y seis perfiles. Cada ajuste indica su riesgo.
- **O2.** Crea un punto de restauración antes de aplicar. Si no puede, no cambia nada salvo que el usuario decida seguir sin él.
- **O3.** Avisa si Windows deshace un ajuste y lo repone cuando el usuario lo pide.
- **O4.** Solo aplica acciones del catálogo, que va dentro del propio programa.

### Juegos, Programas y Mantenimiento

- **J1.** Encuentra los juegos de Steam y Epic y asigna cada uno a la tarjeta gráfica dedicada.
- **P1.** Desinstala varios programas en cola, e instala y actualiza con WinGet.
- **P2.** Decide qué programas se abren al iniciar Windows.
- **M1.** Explica cada reparación de Windows antes de ejecutarla.
- **M2.** Cambia el DNS, con cifrado, y permite volver al automático.

### Almacenamiento

- **A1.** Se abre en el análisis de disco, con un mapa de lo que más ocupa.
- **A2.** La limpieza enseña los archivos antes de borrarlos.

### Cambios

- **C1.** Guarda cada cambio con el valor de antes y el de después.
- **C2.** Se puede deshacer un cambio suelto o el último lote.
- **C3.** Al deshacer solo escribe los valores de ese ajuste, aunque alguien haya modificado el historial.
- **C4.** Las apps de Windows que se quitan no vuelven al deshacer: se reinstalan desde Microsoft Store.

### Instalación y uso diario

- **I1.** Se instala en Archivos de programa. También hay una versión portable de un solo archivo.
- **I2.** Al actualizar conserva los ajustes, el historial y el acceso directo del escritorio, también desde la 0.12.
- **I3.** Al desinstalar pregunta si se recuperan los ajustes de antes. Una desinstalación silenciosa los deja, salvo con `/UNDO`.
- **I4.** Busca versiones nuevas al abrirse; se puede desactivar. Solo se actualiza cuando el usuario lo pide, y antes comprueba el SHA-256.
- **I5.** Los errores se guardan en `errors.log`, en el PC, sin el nombre del usuario en las rutas.
- **I6.** Está en español e inglés, y el idioma se cambia sin reiniciar.

## Fuera de alcance

- Limpiar el registro, «acelerar» la memoria o dar puntuaciones alarmistas.
- Controladores de kernel.
- Por ahora: firma de código, winget y Microsoft Store.
