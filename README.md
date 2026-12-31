# CodeBlast 🚀

![CodeBlast Header](assets/codeblast-header.png)

**El puente definitivo entre tu código fuente y los LLMs de alto contexto.**

**CodeBlast** es una herramienta de escritorio ultrarrápida y nativa para Windows (WPF) que transforma proyectos de software, documentos y colecciones de archivos en un único contexto estructurado y optimizado para la inteligencia artificial. Desde repositorios de código hasta manuscritos completos, facilita el trabajo con grandes volúmenes de información al empaquetar tu proyecto —limpio y ensamblado— en el portapapeles o en un único archivo en formato `.txt` o `.md`, listo para modelos de lenguaje de gran tamaño (LLMs) como Claude de Anthropic, GPT de OpenAI y Gemini de Google.

---

## 🧠 La Filosofía: Contexto Total vs. "Vibe Coding"

Actualmente, el desarrollo asistido por IA está dominado por agentes integrados en los IDEs (Copilot, Cursor, Windsurf, etc.). Esta metodología, conocida como *"vibe coding"*, es excelente para la creación inicial de andamiajes (scaffolding) y ediciones locales.

Sin embargo, **los agentes de IDE sufren de "ceguera de contexto" (Tunnel Vision)**. Dependen de sistemas de recuperación (RAG) o de la selección manual de fragmentos de código. Cuando un proyecto crece en tamaño y complejidad, estos agentes pierden la visión panorámica:

* Fallan al identificar cuellos de botella arquitectónicos globales.
* Introducen condiciones de carrera (Race Conditions) al no comprender el flujo completo de los subprocesos.
* Se les dificulta o son incapaces de realizar refactorizaciones profundas que cruzan múltiples capas del sistema.

**La solución es el Contexto Total (Holistic Context).**
Los LLMs modernos tienen ventanas de contexto masivas (de 200K a 2 Millones de tokens). Al proporcionarles el código fuente *completo* y estructurado de tu proyecto, el LLM adquiere **omnisciencia arquitectónica**. Puede ver cómo interactúa la UI con el backend, cómo se maneja el estado global y dónde están las ineficiencias de I/O.

**CodeBlast** nace para resolver el problema de empaquetar ese contexto de forma instantánea, descartando el "ruido" (binarios, dependencias, carpetas de compilación) y entregando solo la lógica de negocio que el LLM necesita ver.

### 📖 El caso de éxito: CodeBlast construyendo CodeBlast

CodeBlast es el mejor ejemplo de su propia utilidad. En sus primeras versiones, fue desarrollado mediante *vibe coding* con agentes de IDE. Rápidamente alcanzó un estado funcional, pero con graves problemas de rendimiento: la interfaz se congelaba, la lectura de archivos era secuencial y el conteo de tokens tardaba mucho en proyectos medianos. Los agentes del IDE, a pesar de tener el proyecto "a mano", no lograron optimizarlo.

Al usar CodeBlast para extraer el contexto completo y pasarlo a un LLM actuando como "Arquitecto Líder", se logró en tiempo récord:

1. Una reescritura asíncrona total usando `Parallel.ForEachAsync`.
2. La implementación de un sistema de caché de tokens en disco.
3. La resolución de condiciones de carrera mediante bloqueos (`lock`) precisos en memoria.
4. La integración de `DotNet.Glob` para un filtrado profesional de exclusiones.

---

### 🎩 "El Truco": La Metodología Arquitecto + Agente

El verdadero poder de CodeBlast no radica solo en leer código, sino en cómo habilita un flujo de trabajo imbatible de dos pasos. Cuando el "Vibe Coding" tradicional falla porque el agente del IDE no logra comprender el error o se enreda en bucles de código roto, aplicamos esta metodología:

1. **Extracción (CodeBlast):** Extraemos el contexto holístico del proyecto y se lo entregamos a un LLM avanzado (Claude, GPT o Gemini) en su interfaz web.
2. **El Arquitecto (El LLM de alto contexto):** Le asignamos al LLM el rol de "Arquitecto Líder". Al tener la visión panorámica del sistema, el Arquitecto no escribe código directamente en tu IDE, sino que diagnostica el problema estructural y **redacta un plan de acción estricto y paso a paso (Instrucciones de Implementación a solicitud)**.
3. **El Operario (El Agente del IDE):** Creamos un documento Markdown o txt con las **Instrucciones de Implementación** generado por el Arquitecto y se lo pasamos al agente de nuestro IDE (Cursor, Windsurf, Copilot). Al recibir instrucciones precisas, delimitadas y con el problema ya resuelto lógicamente, el agente actúa como un programador impecable, ejecutando los cambios sin alucinaciones ni pérdida de contexto.

CodeBlast es el puente esencial que hace posible esta sinergia entre la inteligencia arquitectónica pura y la ejecución automatizada.

---

## 💡 La Estrategia de Consolidación de Contexto (Más Allá del Código)

La mayoría de los profesionales interactúan con las IAs mediante "prompts" cortos, desaprovechando las ventanas de contexto masivas de los modelos modernos (que hoy superan los millones de tokens).

La **Estrategia de Consolidación de Contexto** consiste en tomar información fragmentada (docenas de archivos sueltos, capítulos de un libro, módulos de código o reportes), unificarla en un único "Payload" estructurado y entregársela al LLM. Al tener la fotografía completa, la IA deja de ser un simple asistente de autocompletado y se convierte en un **co-razonador experto**.

CodeBlast es el motor que automatiza esta consolidación en segundos, expandiendo esta estrategia a múltiples sectores profesionales:

* 💻 **Equipos de Desarrollo:** Analizar arquitecturas legadas, buscar vulnerabilidades que cruzan múltiples microservicios o documentar APIs enteras en un solo paso.
* ⚖️ **Firmas Legales y Auditoría:** Cargar 50 contratos en formato `.docx` y pedirle a la IA: *"Analiza todos estos acuerdos y hazme un reporte si alguna cláusula de confidencialidad contradice nuestras políticas estándar."*
* 🎨 **Editoriales y Maquetadores:** Exportar una revista entera a `.idml`, pasarla por CodeBlast y pedirle al LLM: *"Revisa la ortografía, gramática y coherencia de estilo en todos los artículos de esta edición antes de mandarla a imprenta."*

### ✍️ Caso de Uso en Profundidad: El Escritor / Guionista

Imagina a un novelista escribiendo una obra de ciencia ficción. Tiene 25 capítulos repartidos en distintos archivos `.docx` y una carpeta entera con notas sobre la construcción del mundo (World-building).

Al sufrir un bloqueo creativo, el autor podría intentar resumirle la historia a ChatGPT, perdiendo matices vitales. Con **CodeBlast**, la estrategia cambia:

1. El escritor selecciona la carpeta raíz de su libro. CodeBlast extrae el texto puro de todos los `.docx` en menos de 2 segundos, ignorando imágenes o formatos pesados.
2. Genera el *Payload* y lo pega en un LLM de alto contexto (como Claude o Gemini).
3. Escribe el prompt: *"Actúa como un editor literario profesional. Acabas de leer el manuscrito completo de mi novela. ¿Existen agujeros de trama (plot holes) entre las reglas de los viajes espaciales que establecí en el Capítulo 3 y el desenlace del Capítulo 22? Sugiéreme 3 rumbos distintos para resolver el conflicto final manteniendo la coherencia de los personajes."*

El resultado es un análisis profundo, fundamentado en la obra real y no en resúmenes. Esa es la magia de la consolidación de contexto.

---

## ✨ Características Principales

* ⚡ **Velocidad Extrema:** Procesamiento paralelo y caché inteligente en disco (`.codeblast-cache.json`).
* 🎯 **Conteo Preciso de Tokens:** Integración nativa con `TiktokenSharp` (`cl100k_base`) y `OutputTokenCount` exacto para saber cuánto contexto consumirás antes de enviarlo al LLM.
* 🛡️ **Exclusiones Inteligentes (v1.2.0):** Separación y persistencia independiente de `.gitignore` y `.codeblastignore`, con precedencia de negación (`!`) para rescatar archivos o carpetas (ej. `!Instruc/` o `!ruta/archivo.ext`), además de reglas globales (ej. `node_modules`, `bin/`).
* 🖼️ **Binarios con Metadatos Nativos (v1.2.0):** Inclusión opcional de archivos binarios en el FileMap con metadatos sin dependencias externas (tamaño, categoría, dimensiones de imágenes —incl. `.webp` y `.svg`— y versión en `.exe`/`.dll`), sin volcar el contenido binario crudo. Opción para tratar `.svg` como texto XML (por defecto) o como imagen.
* 🔄 **Actualizaciones Manuales (v1.2.0):** Verificador en *Acerca de* → *Buscar actualizaciones*, sin conexiones automáticas al iniciar ni al abrir la ventana.
* 🧵 **Estabilidad Reforzada (v1.2.0):** Concurrencia segura en `TokenCache` y `Logger`, `OutputMode` completo también en Markdown y conteo preciso de `OutputTokenCount`.
* 🔺 **Envíos incrementales / Línea base SHA-256 (v1.3.0):**
  * Botón **`Δ Modif.`** que re-escanea y selecciona únicamente los archivos nuevos o modificados desde el último envío.
  * **Hash SHA-256 sobre el texto extraído** con saltos de línea normalizados (`\r\n`/`\r` → `\n`), evitando falsos positivos por diferencias CRLF/LF o por regrabados de `.docx`/`.odt`/`.idml`; para archivos binarios se hashea directamente el contenido crudo.
  * **FileMap completo** con etiquetas de estado (`[+]`, `[M]`, `[R]`, `[M, no incluido]`, `[+, no incluido]`) y cabecera `Update (delta since ...)` para que el LLM conozca el alcance exacto del incremento.
  * **Detección de eliminados** (distinguiendo archivos borrados de los excluidos por reglas) y **renombrados 1-a-1 inequívocos** (`A → B`) sin reenviar el cuerpo del archivo.
  * **Estado fuera del repositorio** en `%AppData%\CodeBlast\projects\<hash>\state.json`, con modo automático/manual y acciones *Confirmar último envío*, *Deshacer último envío* y *Fijar base actual*.
  * **Correcciones de confiabilidad:** `Copiar`/`Exportar` regeneran siempre, `⚡ Generar` previsualiza exactamente el payload delta sin alterar el snapshot pendiente, y se distingue explícitamente entre archivos vacíos (sí enviados) y errores de lectura (no marcados como enviados).
* 📦 **Formatos Optimizados:** Exporta en un formato XML-Like (ideal para Claude) o Markdown (ideal para GPT/Gemini), incluyendo un mapa de árbol (File Map) del proyecto.
* 📝 **Gestor de Prompts:** Crea, edita y reutiliza plantillas de instrucciones. Inyecta automáticamente contexto (nombre del proyecto, número de archivos, tokens, fecha) en tus prompts mediante variables como `{{ProjectName}}`, `{{FileCount}}`, `{{TokenCount}}` y `{{Date}}`. Configura la posición del prompt (antes o después del código) para maximizar la efectividad con tu LLM preferido.

---

## 📸 Interfaz de Usuario

### Ventana Principal

![CodeBlast Main UI](assets/ui-main.png)

La interfaz principal incluye el árbol de archivos, preview, barra de formato, el selector de prompts (**v1.1.0**) y — **nuevo en v1.3.0** — los botones compactos del pie del árbol (`☑ Todo`, `☐ Nada`, `Δ Modif.` y el menú `⋯` de línea base).

---

## 📚 Manual de Usuario

CodeBlast está diseñado para ser intuitivo y de cero fricción.

### 1. Abrir un Proyecto

Haz clic en **"Abrir carpeta"** y selecciona la raíz de tu proyecto. CodeBlast escaneará instantáneamente la estructura, ignorando automáticamente los archivos binarios y las carpetas de compilación o dependencias excluidas.

> **La Regla de Oro de los Formatos:**
>
> CodeBlast no solo procesa código; extrae texto puro a la velocidad del rayo de documentos modernos (`.docx`, `.odt`) y proyectos de maquetación de Adobe InDesign (`.idml`). Al procesarlos en memoria y sin dependencias pesadas, elimina estilos y geometrías para entregarle a la IA contexto 100% limpio.  
> *¿Tienes archivos heredados (`.doc`, `.rtf`) o `.pdf`? Simplemente usa la función "Guardar como .docx" en tu editor o "Exportar a IDML" en InDesign antes de pasarlos por CodeBlast. Esto garantiza un rendimiento extremo y precisión absoluta.*

### 2. Visualización y Selección

* **Árbol de Archivos:** Navega por tu proyecto. Puedes marcar o desmarcar carpetas enteras o archivos individuales. La UI actualizará en tiempo real el contador de archivos y tokens.
* **Preview:** Haz clic en el nombre de cualquier archivo para ver su contenido y sus metadatos (tamaño y tokens) en el panel derecho.
* **Filtro Visual:** Usa la barra de búsqueda superior para encontrar rápidamente un archivo. (Nota: La búsqueda solo filtra la vista, no modifica tu selección).
* **Botones compactos del pie del árbol (v1.3.0):** `☑ Todo` selecciona todos los archivos, `☐ Nada` los deselecciona y **`Δ Modif.`** re-escanea el proyecto y marca únicamente los archivos nuevos o modificados desde la última línea base (el *tooltip* muestra el resumen del delta). El botón **`⋯`** abre el menú de línea base: *✓ Confirmar último envío*, *↩ Deshacer último envío* y *📌 Fijar base actual*.

### 3. Configuración (3 pestañas)

Haz clic en **"⚙ Config"** para abrir los ajustes del proyecto, organizados desde **v1.2.0** en tres pestañas:

#### Pestaña *Exclusiones*

![Settings — Exclusiones](assets/ui-settings-exclusiones.png)

* **Checkboxes independientes y persistidos:** *Respetar reglas de `.gitignore`* y *Respetar reglas de `.codeblastignore`*. `.codeblastignore` se evalúa después de `.gitignore`, por lo que una negación como `!Instruc/` o `!ruta/archivo.ext` rescata elementos excluidos (incluso frente a las exclusiones globales).
* **Ocultar archivo de caché:** Evita que `.codeblast-cache.json` ensucie el árbol y el payload.
* **Reglas Personalizadas del Proyecto:** Acceso al editor de `.codeblastignore` (ver sección 4).

#### Pestaña *Salida*

![Settings — Salida](assets/ui-settings-salida.png)

* **Formato de Salida:** `XML-Like` (`<file path="...">`, ideal para Claude) o `Markdown` (ideal para GPT/Gemini). El conteo de tokens se ajusta automáticamente a esta selección y respeta el modo elegido en la barra inferior (*Ambos* / *Solo FileMap* / *Solo Contenido*).
* **Inyección de Prompts:** *Arriba (Pre-Prompt)* o *Abajo (Call to Action)*, según quieras dar contexto general o forzar al modelo a ejecutar acciones al final del archivo.
* **Línea Base de Cambios (v1.3.0):** *Actualizar línea base automáticamente al copiar o exportar contenido* (activada por defecto). Si la desactivas, el envío queda pendiente y puedes confirmarlo manualmente desde el menú `⋯` con **✓ Confirmar último envío** (o descartarlo con *↩ Deshacer último envío* / fijar la base actual con *📌 Fijar base actual*). En modo automático la línea base solo se actualiza si la operación de copiado/exportación tuvo éxito y el modo elegido incluye contenido (nunca en *Solo FileMap*).

#### Pestaña *Binarios*

![Settings — Binarios](assets/ui-settings-binarios.png)

* **Incluir archivos binarios en el FileMap y metadatos en el volcado:** Añade tamaño, categoría, dimensiones de imágenes (incl. `.webp` y `.svg`) y versión de `.exe`/`.dll` como metadatos, sin leer el contenido binario crudo.
* **Tratar archivos `.svg` como imágenes (binarios):** Por defecto los `.svg` se tratan como texto XML; actívalo si tu proyecto tiene muchos SVG pesados para mostrarlos solo como metadatos de imagen.

> **Nota histórica:** La captura anterior de una sola pantalla sigue disponible en `assets/ui-settings.png`.

### 4. Editor de `.codeblastignore`

¿Tienes archivos específicos de tu entorno local que el LLM no necesita ver? Haz clic en **"📝 Editar .codeblastignore"** dentro de la configuración.

![CodeBlast Ignore Editor](assets/ui-ignore-editor.png)

Se abrirá un editor interno nativo donde puedes escribir reglas (soporta sintaxis Glob estándar como `*.suo`, `docs/`, etc.). Al guardar, CodeBlast recargará el proyecto automáticamente aplicando tus nuevas reglas.

### 5. Selector de Prompts y Gestor

En la barra inferior, entre los botones de formato y los de exportación, encontrarás el nuevo **selector de prompts**:

* **ComboBox "Instrucción":** Selecciona una plantilla de prompt para inyectar junto al código generado. La selección se guarda en tu configuración.
* **Botón ✏️ "Gestionar":** Abre el **Gestor de Prompts**, donde puedes crear, editar, eliminar y restaurar plantillas. Usa variables como `{{ProjectName}}`, `{{FileCount}}`, `{{TokenCount}}` y `{{Date}}` para inyectar contexto dinámico.

![CodeBlast Prompt Manager](assets/ui-prompt-manager.png)

> **Nota:** Si no seleccionas ninguna plantilla (o eliges "--- Sin instrucción ---"), el código se exporta sin modificar, igual que en versiones anteriores.

### 6. Generar y Exportar

En la barra inferior, selecciona qué deseas incluir:

* **Ambos:** Mapa del proyecto + Contenido del código.
* **Solo FileMap:** Útil si solo quieres que el LLM analice la estructura arquitectónica.
* **Solo Contenido:** Solo el código fuente.

Una vez decidido, puedes **"⚡ Generar"** (para verlo en la pestaña *Output*), **"📋 Copiar Output"** (directo al portapapeles, incluso si estás en la pestaña *Preview*) o **"💾 Exportar Archivo"** para guardarlo en tu disco como `.txt` o `.md` según tu configuración.

Con **v1.3.0**, **"⚡ Generar"** muestra exactamente el payload que se enviaría —incluyendo la cabecera `Update (delta since ...)`, etiquetas `[+]`/`[M]`/`[R]` y secciones `<renamed-files>`/`<deleted-files>`— **sin confirmar ni modificar la línea base pendiente**. **"📋 Copiar Output"** y **"💾 Exportar Archivo"** regeneran siempre el contenido antes de enviarlo para no volcar un payload obsoleto, y solo actualizan la línea base si la operación tiene éxito y el modo incluye contenido.

### 7. Actualizaciones manuales

Abre **Acerca de CodeBlast** y pulsa **"🔄 Buscar actualizaciones"** para consultar la última versión publicada en GitHub. CodeBlast **no realiza peticiones de red automáticas** al iniciar ni al abrir esta ventana: la comprobación solo ocurre cuando lo solicitas. Si hay una versión nueva, aparecerá el botón **"⬇ Ver Release vX.Y.Z"**, que abre únicamente el enlace oficial del repositorio `FrkL81/CodeBlast`.

---

## 🛠️ Compilar y empaquetar desde el código fuente

CodeBlast está construido en **.NET 10** y **WPF**. Desde la raíz del repositorio, ejecuta el script de publicación (app C# basada en archivo) para generar automáticamente ambas variantes de Release:

```bash
dotnet run build_CodeBlast.cs
```

El script detecta la versión leyendo `<Version>` de `CodeBlast.App/CodeBlast.App.csproj`, ejecuta primero las pruebas en `Release`, publica y empaqueta los dos `.zip` en `artifacts/release/` (incluyendo `CodeBlast.exe`, `LICENSE` y `README.md`) y genera `SHA256SUMS.txt`:

* **`CodeBlast-v1.3.0-win-x64-standalone.zip`** — *Standalone*: incluye el runtime de .NET 10; no requiere instalar nada en el PC de destino (archivo más grande, máxima compatibilidad).
* **`CodeBlast-v1.3.0-win-x64-framework-dependent.zip`** — *Framework-dependent*: mucho más ligero, pero requiere que el usuario tenga instalado el **Desktop Runtime de .NET 10**.

### Verificación de integridad

Comprueba el hash de un `.zip` con PowerShell:

```powershell
Get-FileHash CodeBlast-v1.3.0-win-x64-standalone.zip -Algorithm SHA256
```

O valida los dos archivos a la vez contra `SHA256SUMS.txt` (en la carpeta `artifacts/release/`):

```bash
sha256sum -c SHA256SUMS.txt
```

> Si prefieres publicar manualmente una sola variante, puedes usar `dotnet publish CodeBlast.App/CodeBlast.App.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true` (framework-dependent) o añadir `--self-contained true -p:IncludeNativeLibrariesForSelfExtract=true` (standalone).

---

## 💖 Apoyo y Donaciones

CodeBlast es una herramienta gratuita y de código abierto. La desarrollamos para solucionar un problema real en nuestro flujo de trabajo diario.

Si esta herramienta te está ahorrando horas de copiar y pegar código, o te ha ayudado a destrabar un problema arquitectónico grave con tu LLM favorito, **considera invitarnos un café** usando el botón **"☕ Apoyar"** en la aplicación, o directamente a través del siguiente enlace. ¡Cada grano de café se convierte en líneas de código!

[![Apoyar en Gumroad](https://img.shields.io/badge/Apoyar_en-Gumroad-ff90e8?style=for-the-badge&logo=gumroad&logoColor=black)](https://frkl81.gumroad.com/l/CodeBlast)

---

*Diseñado con precisión algorítmica y pasión por el código limpio.*
