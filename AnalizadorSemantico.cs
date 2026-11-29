#nullable enable
using System;
using System.Collections.Generic;

namespace LexerProject
{
    /// <summary>Nombres de los tres tipos de error semántico.</summary>
    public static class TiposErrorSemantico
    {
        public const string VariableNoDeclarada = "VARIABLE NO DECLARADA";
        public const string DeclaracionDoble    = "DECLARACION DOBLE";
        public const string TiposIncompatibles  = "TIPOS INCOMPATIBLES";
    }

    /// <summary>Un error semántico registrado por el analizador.</summary>
    public class ErrorSemantico
    {
        public string Tipo { get; }
        public string Lexema { get; }
        public string Detalle { get; }
        public int Fila { get; }
        public int Columna { get; }

        public ErrorSemantico(string tipo, string lexema, string detalle, int fila, int columna)
        {
            Tipo = tipo;
            Lexema = lexema;
            Detalle = detalle;
            Fila = fila;
            Columna = columna;
        }

        public override string ToString()
        {
            return "[ERROR SEMÁNTICO]" + Environment.NewLine +
                   $"Tipo: {Tipo}" + Environment.NewLine +
                   $"Lexema: \"{Lexema}\"" + Environment.NewLine +
                   $"Detalle: {Detalle}" + Environment.NewLine +
                   $"Fila: {Fila}" + Environment.NewLine +
                   $"Columna: {Columna}";
        }
    }

    /// <summary>Grupo al que pertenece el operador de un nodo binario.</summary>
    public enum ClaseOperador
    {
        Asignacion,   // <-
        Aritmetico,   // + - * /
        Relacional,   // < > <= >= = <>
        Desconocido   // lexema que el Parser nunca debería producir
    }

    /// <summary>
    /// Lexemas de los operadores tal como el Parser los deja en NodoAST.Tipo,
    /// y su clasificación en grupos.
    /// </summary>
    public static class Operadores
    {
        public const string Asignacion     = "<-";
        public const string Suma           = "+";
        public const string Resta          = "-";
        public const string Multiplicacion = "*";
        public const string Division       = "/";
        public const string MenorQue       = "<";
        public const string MayorQue       = ">";
        public const string MenorIgual     = "<=";
        public const string MayorIgual     = ">=";
        public const string Igual          = "=";
        public const string Diferente      = "<>";

        public static ClaseOperador Clasificar(string lexema)
        {
            switch (lexema)
            {
                case Asignacion:
                    return ClaseOperador.Asignacion;

                case Suma:
                case Resta:
                case Multiplicacion:
                case Division:
                    return ClaseOperador.Aritmetico;

                case MenorQue:
                case MayorQue:
                case MenorIgual:
                case MayorIgual:
                case Igual:
                case Diferente:
                    return ClaseOperador.Relacional;

                default:
                    return ClaseOperador.Desconocido;
            }
        }
    }

    /// <summary>
    /// Analizador semántico.
    ///
    ///     Archivo -> Lexer -> List&lt;Token&gt; -> Parser -> AST -> AnalizadorSemantico
    ///
    /// ComprobarTipos() recorre el AST en POSTORDEN (hijos primero, después el
    /// padre), completa NodoAST.TipoDato y enriquece la tabla de tokens que
    /// imprime Program.cs con la columna Tipo_Dato: cada hoja que recibe tipo
    /// (identificador, literal numérico, tipo de una declaración) escribe ese
    /// mismo tipo, o Error, en el Token del que salió.
    ///
    /// SISTEMA ANTI-CASCADA
    /// --------------------
    /// Un error se reporta UNA sola vez, en el nodo donde nace. Después se
    /// marca con TipoDato.Error y todo lo que dependa de él lo hereda sin
    /// reportar nada más:
    ///
    ///   1. Variable no declarada: se reporta en el primer uso y el lexema se
    ///      registra con tipo Error. Los usos siguientes de ese identificador
    ///      leen Error de los registros y no vuelven a reportar.
    ///   2. Operación / condición / asignación con algún operando en Error:
    ///      el nodo queda en Error y NO se reporta (la causa ya se reportó
    ///      más abajo). Ni siquiera se evalúan las reglas de compatibilidad.
    ///   3. Declaración doble: se reporta y se conserva el tipo de la PRIMERA
    ///      declaración (no se sobrescribe), así los usos de esa variable no
    ///      generan errores en cascada. Solo la hoja repetida queda en Error.
    ///   4. El Error NO sube a nodos de construcción (INSTRUCCIONES,
    ///      CONDICIONAL, MIENTRAS, ...): una instrucción con error no
    ///      contamina a las demás, y los cuerpos de SI/MIENTRAS se siguen
    ///      analizando aunque su condición esté en Error.
    ///   5. Operandos independientes con errores distintos (a + b, ambos sin
    ///      declarar) SÍ reportan ambos: son dos causas distintas.
    /// </summary>
    public class AnalizadorSemantico
    {
        // Tipo registrado de cada identificador (lexema -> Entero | Real | Error).
        // Es el estado interno del análisis; lo que se muestra al usuario es la
        // columna Tipo_Dato de la tabla de tokens.
        private readonly Dictionary<string, TipoDato> _simbolos =
            new Dictionary<string, TipoDato>(StringComparer.Ordinal);

        // Tokens indexados por su posición (fila, columna) para poder escribir el
        // Tipo_Dato en el token que originó cada hoja del AST.
        private readonly Dictionary<(int Fila, int Columna), Token> _tokens =
            new Dictionary<(int, int), Token>();

        private readonly List<ErrorSemantico> _errores = new List<ErrorSemantico>();

        public IReadOnlyList<ErrorSemantico> Errores => _errores;
        public bool HayErrores => _errores.Count > 0;

        // ------------------------------------------------------------
        // Punto de entrada
        // ------------------------------------------------------------

        /// <summary>
        /// Analiza el AST completo. Solo debe llamarse con un AST sin errores
        /// sintácticos. Cada análisis parte de registros y errores vacíos.
        ///
        /// tokens: la misma List&lt;Token&gt; que se imprime en la tabla. Su columna
        /// Tipo_Dato se limpia al empezar y se va llenando a medida que el
        /// análisis identifica el tipo de cada hoja (o su Error). Es opcional:
        /// sin tokens el análisis funciona igual, solo que sin enriquecer la tabla.
        /// </summary>
        public void Analizar(NodoAST raiz, IEnumerable<Token>? tokens = null)
        {
            if (raiz == null) throw new ArgumentNullException(nameof(raiz));

            _simbolos.Clear();
            _errores.Clear();
            _tokens.Clear();

            if (tokens != null)
            {
                foreach (Token t in tokens)
                {
                    t.Tipo_Dato = null;
                    _tokens[(t.Fila, t.Columna)] = t;
                }
            }

            ComprobarTipos(raiz, noEsUso: false);
        }

        /// <summary>
        /// Asigna el tipo a una HOJA del AST y lo escribe también en la columna
        /// Tipo_Dato del token correspondiente (misma fila y columna).
        /// </summary>
        private void TiparHoja(NodoAST hoja, TipoDato? tipo)
        {
            hoja.TipoDato = tipo;

            if (_tokens.TryGetValue((hoja.Fila, hoja.Columna), out Token? token))
                token.Tipo_Dato = tipo;
        }

        // ------------------------------------------------------------
        // Recorrido en POSTORDEN
        // ------------------------------------------------------------

        /// <summary>
        /// Visita primero a todos los hijos y después al nodo. El parámetro
        /// noEsUso es true solo para los hijos directos de DECLARACION y de
        /// PROGRAMA, donde un identificador NO es el uso de una variable:
        ///   - DECLARACION: el identificador se DECLARA (lo registra el padre,
        ///     ya con el tipo conocido).
        ///   - PROGRAMA: el identificador es el nombre del algoritmo.
        /// </summary>
        private void ComprobarTipos(NodoAST nodo, bool noEsUso)
        {
            // 1) Hijos primero.
            bool esDeclaracion = nodo.Tipo == TiposNodo.Declaracion;
            bool esPrograma = nodo.Tipo == TiposNodo.Programa;
            foreach (var hijo in nodo.Hijos)
                ComprobarTipos(hijo, noEsUso: esDeclaracion || esPrograma);

            // 2) Después el nodo, despachado por su categoría.
            switch (nodo.Categoria)
            {
                case CategoriaNodo.Hoja:
                    ComprobarHoja(nodo, noEsUso);
                    break;

                case CategoriaNodo.Operacion:
                    ComprobarOperacion(nodo);
                    break;

                case CategoriaNodo.Construccion:
                    ComprobarConstruccion(nodo);
                    break;
            }
        }

        // ------------------------------------------------------------
        // Construcciones (se distinguen por NodoAST.Tipo)
        // ------------------------------------------------------------

        private void ComprobarConstruccion(NodoAST nodo)
        {
            switch (nodo.Tipo)
            {
                case TiposNodo.Declaracion:
                    ComprobarDeclaracion(nodo);
                    break;

                // Secuencias y estructura: solo agrupan hijos, sin TipoDato propio.
                case TiposNodo.Programa:
                    break;

                // INSTRUCCIONES (secuencia): cada hijo es una instrucción completa
                // (asignación, SI, MIENTRAS, LEER o ESCRIBIR). El postorden las
                // recorre una por una en orden de aparición y cada una comprueba sus
                // propios errores semánticos con los tipos ya registrados
                // por las declaraciones. Las instrucciones son independientes: el
                // Error de una no se propaga a las demás (solo los registros comparten
                // estado, p. ej. una variable ya marcada como no declarada).
                // No devuelve tipo de dato: TipoDato se queda en null.
                case TiposNodo.Instrucciones:
                    break;

                // DECLARACIONES (secuencia): sus hijos son los nodos DECLARACION, ya
                // recorridos en orden de aparición por el postorden; cada uno registró
                // sus identificadores (o reportó la declaración doble).
                // No devuelve tipo de dato: TipoDato se queda en null. Si el programa
                // no declara nada, el nodo existe sin hijos y no se registra ningún tipo.
                case TiposNodo.Declaraciones:
                    break;

                // CONTRARIO (opcionalContrario): su único hijo es el INSTRUCCIONES
                // de la rama alternativa. El postorden ya lo recorrió por completo
                // antes de llegar aquí, así que cada instrucción de la rama se
                // comprobó con los mismos tipos registrados y reportó sus errores.
                // Sin TipoDato propio. Si el SI no tiene rama alternativa, el
                // Parser no crea este nodo (ε), así que nunca hay un CONTRARIO vacío.
                case TiposNodo.Contrario:
                    break;

                case TiposNodo.Condicional:
                    ComprobarCondicional(nodo);
                    break;

                case TiposNodo.Mientras:
                    ComprobarMientras(nodo);
                    break;

                // LEER (entrada): su único hijo es el identificador que se va a leer.
                // Es un USO (no está bajo DECLARACION ni PROGRAMA), así que al
                // visitar la hoja ComprobarUsoIdentificador() ya verificó que esté
                // declarado: si no lo está se reportó VARIABLE NO DECLARADA y la hoja
                // quedó en Error. Cualquier tipo declarado (entero o real) se puede
                // leer. Sin TipoDato propio.
                case TiposNodo.Leer:
                    break;

                case TiposNodo.Escribir:
                    ComprobarEscribir(nodo);
                    break;

                default:
                    throw new InvalidOperationException(
                        $"Construcción desconocida en el AST: \"{nodo.Tipo}\" (fila {nodo.Fila}, col {nodo.Columna}).");
            }
        }

        /// <summary>
        /// CONDICIONAL: hijos = condición, INSTRUCCIONES [, CONTRARIO].
        ///
        /// 1) Comprueba que la condición sea LOGICO.
        /// 2) Las instrucciones del bloque (y las del CONTRARIO, si existe) ya
        ///    se visitaron: el postorden recorre todos los hijos antes que el
        ///    padre, así que sus errores ya están reportados y no dependen de
        ///    que la condición sea válida.
        /// </summary>
        private void ComprobarCondicional(NodoAST condicional)
            => ComprobarCondicionLogica(condicional.Hijos[0], "SI");

        /// <summary>
        /// MIENTRAS: hijos = condición, INSTRUCCIONES.
        ///
        /// 1) Comprueba que la condición sea LOGICO.
        /// 2) Las instrucciones del ciclo ya se visitaron en el postorden,
        ///    independientemente de que la condición sea válida.
        /// </summary>
        private void ComprobarMientras(NodoAST mientras)
            => ComprobarCondicionLogica(mientras.Hijos[0], "MIENTRAS");

        /// <summary>
        /// Comprobación común de SI y MIENTRAS: la condición debe ser LOGICO.
        ///
        /// Si está en Error, la causa ya se reportó más abajo: no se reporta
        /// nada más (anti-cascada). CONDICIONAL y MIENTRAS no llevan TipoDato
        /// propio (son sentencias) y el Error de su condición no sube al padre.
        /// </summary>
        private void ComprobarCondicionLogica(NodoAST condicion, string estructura)
        {
            if (EsError(condicion))
                return;

            if (condicion.TipoDato != TipoDato.Logico)
                // La gramática solo produce comparaciones como condición, y toda
                // comparación válida se tipa Logico: esto indica un fallo interno.
                throw new InvalidOperationException(
                    $"La condición del {estructura} no es lógica (fila {condicion.Fila}, col {condicion.Columna}).");
        }

        /// <summary>
        /// ESCRIBIR (salida): hijos = elementos, cada uno una CADENA, un
        /// identificador o una expresión.
        ///
        /// Los identificadores y las expresiones ya se comprobaron en el
        /// postorden (variable no declarada, reglas aritméticas). Aquí se
        /// verifica que cada elemento a imprimir quedó correctamente tipado:
        ///
        ///   CADENA                   -> válido, no lleva tipo de dato
        ///   entero / real            -> válido
        ///   Error                    -> ya se reportó más abajo: silencio (anti-cascada)
        ///   sin tipo / logico        -> fallo interno (la gramática no lo permite)
        ///
        /// Cada elemento es independiente: el error de uno no afecta a los
        /// demás. ESCRIBIR no lleva TipoDato propio.
        /// </summary>
        private void ComprobarEscribir(NodoAST escribir)
        {
            foreach (NodoAST elemento in escribir.Hijos)
            {
                if (elemento.Tipo == TokenTypes.Cadena)
                    continue;

                if (EsError(elemento))
                    continue;

                if (elemento.TipoDato is TipoDato t && EsNumerico(t))
                    continue;

                throw new InvalidOperationException(
                    $"Elemento de ESCRIBIR sin tipo válido: \"{elemento.Tipo}\" " +
                    $"(fila {elemento.Fila}, col {elemento.Columna}).");
            }
        }

        // ------------------------------------------------------------
        // Hojas
        // ------------------------------------------------------------

        private void ComprobarHoja(NodoAST hoja, bool noEsUso)
        {
            switch (hoja.Tipo)
            {
                case TokenTypes.Entero:
                case TokenTypes.TipoEntero:
                    TiparHoja(hoja, TipoDato.Entero);
                    break;

                case TokenTypes.Real:
                case TokenTypes.TipoReal:
                    TiparHoja(hoja, TipoDato.Real);
                    break;

                case TokenTypes.Identificador:
                    // En una DECLARACION el identificador se declara (lo resuelve el
                    // padre en ComprobarDeclaracion) y en PROGRAMA es el nombre del
                    // algoritmo: en ambos casos no es un uso y no se busca en los registros.
                    if (!noEsUso)
                        ComprobarUsoIdentificador(hoja);
                    break;

                case TokenTypes.Cadena:
                    // Válida solo dentro de ESCRIBIR; no tiene tipo de dato.
                    break;

                default:
                    throw new InvalidOperationException(
                        $"Hoja desconocida en el AST: \"{hoja.Tipo}\" (fila {hoja.Fila}, col {hoja.Columna}).");
            }
        }

        /// <summary>
        /// ERROR 1 — Variable no declarada.
        /// Un identificador usado (expresión, condición, LEER, lado izquierdo
        /// de una asignación) debe tener ya un tipo registrado por una declaración.
        /// </summary>
        private void ComprobarUsoIdentificador(NodoAST id)
        {
            string lexema = id.Valor!;

            if (_simbolos.TryGetValue(lexema, out TipoDato registrado))
            {
                // Entero/Real: uso válido. Error: ya se reportó antes -> silencio.
                TiparHoja(id, registrado);
                return;
            }

            Reportar(TiposErrorSemantico.VariableNoDeclarada, lexema,
                     $"El identificador '{lexema}' se usa sin haber sido declarado.",
                     id.Fila, id.Columna);

            _simbolos[lexema] = TipoDato.Error;
            TiparHoja(id, TipoDato.Error);
        }

        // ------------------------------------------------------------
        // Declaraciones
        // ------------------------------------------------------------

        /// <summary>
        /// ERROR 2 — Declaración doble.
        /// DECLARACION: hijos = identificadores..., tipo (TIPO_ENTERO | TIPO_REAL).
        /// Cada identificador se registra con el tipo de la declaración; si ya
        /// existe registrado se reporta y se conserva el tipo original.
        /// </summary>
        private void ComprobarDeclaracion(NodoAST declaracion)
        {
            if (declaracion.Hijos.Count < 2) return;

            NodoAST nodoTipo = declaracion.Hijos[declaracion.Hijos.Count - 1];
            if (nodoTipo.TipoDato is not TipoDato tipo) return;

            for (int i = 0; i < declaracion.Hijos.Count - 1; i++)
            {
                NodoAST id = declaracion.Hijos[i];
                string lexema = id.Valor!;

                if (!_simbolos.ContainsKey(lexema))
                {
                    _simbolos[lexema] = tipo;
                    TiparHoja(id, tipo);
                }
                else
                {
                    Reportar(TiposErrorSemantico.DeclaracionDoble, lexema,
                             $"El identificador '{lexema}' ya fue declarado.",
                             id.Fila, id.Columna);

                    TiparHoja(id, TipoDato.Error);   // se conserva el tipo original registrado
                }
            }
        }

        // ------------------------------------------------------------
        // Operaciones (aritméticas, relacionales y asignación)
        // ------------------------------------------------------------

        private void ComprobarOperacion(NodoAST op)
        {
            // ---- ANTI-CASCADA ----
            // Si algún operando ya está en Error, la causa se reportó más
            // abajo: este nodo hereda Error y NO se reporta nada más.
            if (EsError(op.Izquierdo) || EsError(op.Derecho))
            {
                op.TipoDato = TipoDato.Error;
                return;
            }

            // ---- Despacho por OPERADOR ----
            switch (Operadores.Clasificar(op.Tipo))
            {
                case ClaseOperador.Asignacion:      // <-
                    ComprobarAsignacion(op);
                    break;

                case ClaseOperador.Aritmetico:      // + - * /
                    ComprobarAritmetica(op);
                    break;

                case ClaseOperador.Relacional:      // < > <= >= = <>
                    ComprobarRelacional(op);
                    break;

                default:
                    throw new InvalidOperationException(
                        $"Operador desconocido en el AST: \"{op.Tipo}\" (fila {op.Fila}, col {op.Columna}).");
            }
        }

        // ---- Reglas de compatibilidad (una función por grupo de operadores) ----

        /// <summary>
        /// EXPRESION ARITMETICA (reglas 1-3): + - * /
        ///
        ///   entero (op) entero            -> entero
        ///   real   (op) real              -> real
        ///   entero (op) real, real (op) entero -> real  (el entero se promueve a real)
        ///
        /// Ninguna combinación de entero/real es incompatible, así que esta
        /// regla nunca reporta error. Si algún operando ya venía en Error,
        /// ComprobarOperacion() propagó el Error antes de llegar aquí
        /// (anti-cascada), de modo que ambos operandos son Entero o Real.
        /// Nota: por la regla 1, entero / entero da entero.
        /// </summary>
        private void ComprobarAritmetica(NodoAST op)
        {
            if (op.Izquierdo.TipoDato is not TipoDato izquierdo ||
                op.Derecho.TipoDato is not TipoDato derecho)
                throw new InvalidOperationException(
                    $"Operando sin tipo en '{op.Tipo}' (fila {op.Fila}, col {op.Columna}).");

            switch (izquierdo, derecho)
            {
                case (TipoDato.Entero, TipoDato.Entero):
                    op.TipoDato = TipoDato.Entero;                      // regla 1
                    break;

                case (TipoDato.Real, TipoDato.Real):
                    op.TipoDato = TipoDato.Real;                        // regla 2
                    break;

                case (TipoDato.Entero, TipoDato.Real):
                case (TipoDato.Real, TipoDato.Entero):
                    op.TipoDato = TipoDato.Real;                        // regla 3: promoción
                    break;

                default:
                    // Operando Logico: la gramática no permite comparaciones dentro de una expresión.
                    throw new InvalidOperationException(
                        $"Operandos imposibles en '{op.Tipo}': {izquierdo}, {derecho} " +
                        $"(fila {op.Fila}, col {op.Columna}).");
            }
        }

        /// <summary>
        /// ASIGNACION (reglas 4-5): se comprueba el tipo de la expresión y que sea
        /// compatible con el tipo declarado del identificador.
        ///
        ///   variable entera <- valor entero  : válida, resultado entero
        ///   variable real   <- valor real    : válida, resultado real
        ///   variable real   <- valor entero  : válida con promoción a real
        ///   variable entera <- valor real    : ERROR (tipos incompatibles)
        ///
        /// El nodo "&lt;-" queda con el tipo de la variable. Si la hoja o la
        /// expresión ya venían en Error, ComprobarOperacion() ya heredó el
        /// Error antes de llegar aquí (anti-cascada), así que aquí ambos
        /// hijos son tipos válidos.
        /// </summary>
        private void ComprobarAsignacion(NodoAST asignacion)
        {
            NodoAST id = asignacion.Izquierdo;
            NodoAST expresion = asignacion.Derecho;

            // Tras el filtro anti-cascada ambos hijos tienen tipo (la hoja del
            // identificador y la expresión ya fueron tipadas en el postorden).
            if (id.TipoDato is not TipoDato tipoVariable ||
                expresion.TipoDato is not TipoDato tipoValor)
                throw new InvalidOperationException(
                    $"Asignación con un lado sin tipo (fila {asignacion.Fila}, col {asignacion.Columna}).");

            switch (tipoVariable, tipoValor)
            {
                case (TipoDato.Entero, TipoDato.Entero):
                case (TipoDato.Real,   TipoDato.Real):
                    asignacion.TipoDato = tipoVariable;
                    break;

                case (TipoDato.Real, TipoDato.Entero):   // regla 4: promoción entero -> real
                    asignacion.TipoDato = TipoDato.Real;
                    break;

                case (TipoDato.Entero, TipoDato.Real):   // regla 5: no se permite
                    ReportarTiposIncompatibles(asignacion, tipoVariable, tipoValor);
                    break;

                default:
                    // Variable Logico o valor Logico: la gramática no lo permite.
                    throw new InvalidOperationException(
                        $"Asignación con tipos imposibles ({tipoVariable} <- {tipoValor}) " +
                        $"en fila {asignacion.Fila}, col {asignacion.Columna}.");
            }
        }

        /// <summary>
        /// CONDICION (reglas 6-8): &lt; &gt; &lt;= &gt;= = &lt;&gt;
        ///
        ///   entero (op) entero               -> logico
        ///   real   (op) real                 -> logico
        ///   entero (op) real, real (op) entero -> logico  (el entero se promueve a real)
        ///
        /// El operador ya quedó validado por el despacho: solo llegan aquí los
        /// seis relacionales (Operadores.Clasificar); cualquier otro lexema
        /// lanza error interno en ComprobarOperacion(). Cualquier combinación
        /// de entero/real es comparable, así que la regla nunca reporta error.
        /// Si algún operando ya venía en Error, ComprobarOperacion() propagó el
        /// Error antes de llegar aquí (anti-cascada).
        /// </summary>
        private void ComprobarRelacional(NodoAST op)
        {
            if (op.Izquierdo.TipoDato is not TipoDato izquierdo ||
                op.Derecho.TipoDato is not TipoDato derecho)
                throw new InvalidOperationException(
                    $"Operando sin tipo en '{op.Tipo}' (fila {op.Fila}, col {op.Columna}).");

            if (!EsNumerico(izquierdo) || !EsNumerico(derecho))
                // Un operando Logico: la gramática no permite comparar comparaciones.
                throw new InvalidOperationException(
                    $"Operandos imposibles en '{op.Tipo}': {izquierdo}, {derecho} " +
                    $"(fila {op.Fila}, col {op.Columna}).");

            // Reglas 6, 7 y 8: entero/entero, real/real y mixto (cualquier orden).
            op.TipoDato = TipoDato.Logico;
        }

        /// <summary>
        /// ERROR 3 — Tipos incompatibles. Lo invoca ComprobarAsignacion en la
        /// regla 5 (variable entera &lt;- valor real). Marca el nodo en Error.
        /// </summary>
        private void ReportarTiposIncompatibles(NodoAST asignacion, TipoDato tipoVariable, TipoDato tipoValor)
        {
            string variable = asignacion.Izquierdo.Valor ?? asignacion.Izquierdo.Tipo;

            Reportar(TiposErrorSemantico.TiposIncompatibles, variable,
                     $"No se puede asignar un valor {NombreTipo(tipoValor)} " +
                     $"a la variable '{variable}' de tipo {NombreTipo(tipoVariable)}.",
                     asignacion.Fila, asignacion.Columna);

            asignacion.TipoDato = TipoDato.Error;
        }

        // ------------------------------------------------------------
        // Utilidades
        // ------------------------------------------------------------

        private static bool EsError(NodoAST nodo) => nodo.TipoDato == TipoDato.Error;

        private static bool EsNumerico(TipoDato t) => t == TipoDato.Entero || t == TipoDato.Real;

        private static string NombreTipo(TipoDato t) => t.ToString().ToLowerInvariant();

        /// <summary>Registra el error y lo imprime en consola (igual que el Parser).</summary>
        private void Reportar(string tipo, string lexema, string detalle, int fila, int columna)
        {
            var err = new ErrorSemantico(tipo, lexema, detalle, fila, columna);
            _errores.Add(err);
            Console.WriteLine(err);
            Console.WriteLine();
        }
    }
}
