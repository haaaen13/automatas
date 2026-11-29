#nullable enable
using System;
using System.Collections.Generic;
using System.Text;

namespace LexerProject
{
    /// <summary>
    /// Tipo de dato asociado a un nodo. El Parser NO lo llena (siempre queda
    /// en null): lo completa el análisis semántico. En expresiones sirve
    /// para guardar el tipo resultante de la expresión.
    ///
    /// Error es el marcador del sistema anti-cascada: indica que el nodo (o
    /// el símbolo) ya produjo un error semántico, así que cualquier nodo que
    /// dependa de él hereda Error en silencio, sin reportar otro error.
    /// </summary>
    public enum TipoDato
    {
        Entero,
        Real,
        Logico,
        Error
    }

    /// <summary>
    /// Clasificación estructural del nodo, para que las fases posteriores
    /// (semántico, generación de código) puedan hacer switch sin adivinar
    /// si un nodo con dos hijos es una operación o una construcción.
    /// </summary>
    public enum CategoriaNodo
    {
        Hoja,          // sin hijos; puede llevar Valor (el lexema)
        Operacion,     // Tipo = lexema del operador; exactamente 2 hijos
        Construccion   // PROGRAMA, DECLARACIONES, CONDICIONAL, ...; N hijos
    }

    /// <summary>
    /// Nombres de los nodos de construcción/secuencia. Las hojas usan
    /// directamente los nombres de TokenTypes (IDENTIFICADOR, ENTERO, REAL,
    /// CADENA, TIPO_ENTERO, TIPO_REAL) y las operaciones usan el lexema del
    /// operador ("+", "<-", "<=", ...).
    /// </summary>
    public static class TiposNodo
    {
        public const string Programa       = "PROGRAMA";
        public const string Declaraciones  = "DECLARACIONES";
        public const string Declaracion    = "DECLARACION";
        public const string Instrucciones  = "INSTRUCCIONES";
        public const string Condicional    = "CONDICIONAL";
        public const string Contrario      = "CONTRARIO";
        public const string Mientras       = "MIENTRAS";
        public const string Leer           = "LEER";
        public const string Escribir       = "ESCRIBIR";
    }

    /// <summary>
    /// Nodo del AST reducido.
    ///
    ///  - Tipo:      qué representa el nodo (nombre de hoja, operador o construcción).
    ///  - Valor:     lexema original; SOLO en hojas, null en cualquier otro nodo.
    ///  - Hijos:     descendientes en el mismo orden en que aparecen en el programa.
    ///  - TipoDato:  null desde el Parser; lo completa el análisis semántico.
    ///  - Fila/Columna: dónde COMIENZA en el fuente el elemento que representa el nodo.
    /// </summary>
    public class NodoAST
    {
        public string Tipo { get; }
        public string? Valor { get; }
        public List<NodoAST> Hijos { get; } = new List<NodoAST>();
        public TipoDato? TipoDato { get; set; }
        public int Fila { get; }
        public int Columna { get; }
        public CategoriaNodo Categoria { get; }

        private NodoAST(string tipo, string? valor, CategoriaNodo categoria, int fila, int columna)
        {
            Tipo = tipo;
            Valor = valor;
            Categoria = categoria;
            Fila = fila;
            Columna = columna;
        }

        // ------------------------------------------------------------
        // Fábricas
        // ------------------------------------------------------------

        /// <summary>Hoja: sin hijos, con el lexema original en Valor.</summary>
        public static NodoAST Hoja(string tipo, string valor, int fila, int columna)
            => new NodoAST(tipo, valor, CategoriaNodo.Hoja, fila, columna);

        /// <summary>Hoja construida directamente desde un token (Tipo = Tipo_Token, Valor = Lexema).</summary>
        public static NodoAST Hoja(Token token)
            => Hoja(token.Tipo_Token, token.Lexema, token.Fila, token.Columna);

        /// <summary>
        /// Operación binaria: Tipo = lexema del operador, Hijos[0] = izquierdo,
        /// Hijos[1] = derecho. No guarda el operador en Valor.
        /// </summary>
        public static NodoAST Binario(string operador, NodoAST izquierdo, NodoAST derecho, int fila, int columna)
        {
            if (izquierdo == null) throw new ArgumentNullException(nameof(izquierdo));
            if (derecho == null) throw new ArgumentNullException(nameof(derecho));

            var nodo = new NodoAST(operador, null, CategoriaNodo.Operacion, fila, columna);
            nodo.Hijos.Add(izquierdo);
            nodo.Hijos.Add(derecho);
            return nodo;
        }

        /// <summary>Operación binaria que comienza donde comienza su operando izquierdo.</summary>
        public static NodoAST Binario(string operador, NodoAST izquierdo, NodoAST derecho)
            => Binario(operador, izquierdo, derecho, izquierdo.Fila, izquierdo.Columna);

        /// <summary>Construcción o secuencia (PROGRAMA, INSTRUCCIONES, CONDICIONAL, ...).</summary>
        public static NodoAST Construccion(string tipo, int fila, int columna, params NodoAST[] hijos)
        {
            var nodo = new NodoAST(tipo, null, CategoriaNodo.Construccion, fila, columna);
            foreach (var h in hijos)
                nodo.Agregar(h);
            return nodo;
        }

        // ------------------------------------------------------------
        // Utilidades
        // ------------------------------------------------------------

        /// <summary>Agrega un hijo conservando el orden; ignora null (producción ε).</summary>
        public void Agregar(NodoAST? hijo)
        {
            if (hijo != null)
                Hijos.Add(hijo);
        }

        public bool EsHoja => Categoria == CategoriaNodo.Hoja;
        public bool EsOperacion => Categoria == CategoriaNodo.Operacion;

        /// <summary>Hijo izquierdo (solo válido si EsOperacion).</summary>
        public NodoAST Izquierdo => Hijos[0];

        /// <summary>Hijo derecho (solo válido si EsOperacion).</summary>
        public NodoAST Derecho => Hijos[1];

        // ------------------------------------------------------------
        // Impresión jerárquica
        // ------------------------------------------------------------

        /// <summary>
        /// Imprime el árbol en consola:
        ///   - Tipo
        ///     - Hijo
        ///       - Hijo
        /// Las hojas muestran además su Valor entre corchetes.
        /// </summary>
        public void Imprimir(bool mostrarPosicion = false)
            => Console.Write(ComoTexto(mostrarPosicion));

        /// <summary>Mismo formato de Imprimir(), pero devuelto como string.</summary>
        public string ComoTexto(bool mostrarPosicion = false)
        {
            var sb = new StringBuilder();
            Volcar(sb, 0, mostrarPosicion);
            return sb.ToString();
        }

        public override string ToString() => Valor == null ? Tipo : $"{Tipo} [{Valor}]";

        private void Volcar(StringBuilder sb, int nivel, bool mostrarPosicion)
        {
            sb.Append(' ', nivel * 2).Append("- ").Append(Tipo);

            if (Valor != null)
                sb.Append(" [").Append(Valor).Append(']');

            if (TipoDato.HasValue)
                sb.Append(" : ").Append(TipoDato.Value.ToString().ToLowerInvariant());

            if (mostrarPosicion)
                sb.Append($"   (fila {Fila}, col {Columna})");

            sb.AppendLine();

            foreach (var hijo in Hijos)
                hijo.Volcar(sb, nivel + 1, mostrarPosicion);
        }
    }
}
