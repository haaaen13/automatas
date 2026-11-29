using System;
using System.Collections.Generic;
using System.Text;

namespace LexerProject
{
    // ------------------------------------------------------------------
    // Nombres EXACTOS de tokens, tal como aparecen en la tabla de la
    // matriz (hoja "Hoja 1", filas 25-43, columnas NOMBRE / ERROR).
    // No se inventan nombres genéricos como "OP" o "STRING": se usan
    // literalmente los nombres que trae la matriz.
    // ------------------------------------------------------------------
    public static class TokenTypes
    {
        public const string Identificador   = "IDENTIFICADOR";   // 100
        public const string Entero          = "ENTERO";          // 101
        public const string Real            = "REAL";            // 102
        public const string Division        = "DIVISION";        // 103
        public const string Suma            = "SUMA";            // 104
        public const string Menos           = "MENOS";           // 105
        public const string Multiplicacion  = "MULTIPLICACION";  // 106
        public const string Igual           = "IGUAL";           // 107
        public const string MayorQue        = "MAYOR_QUE";       // 108
        public const string MayorIgual      = "MAYOR_IGUAL";     // 109
        public const string MenorQue        = "MENOR_QUE";       // 110
        public const string Asignacion      = "ASIGNACION";      // 111
        public const string MenorIgual      = "MENOR_IGUAL";     // 112
        public const string Diferente       = "DIFERENTE";       // 113
        public const string ParentesisIzq   = "PARENTESIS_IZQ";  // 114
        public const string ParentesisDer   = "PARENTESIS_DER";  // 115
        public const string Cadena          = "CADENA";          // 116
        public const string PuntoComa       = "PUNTO_COMA";      // 117
        public const string Coma            = "COMA";            // 118
        public const string Eof             = "EOF";

        // ------------------------------------------------------------------
        // NUEVO: palabras reservadas del lenguaje, numeración 200-213 en el
        // orden exacto solicitado.
        //
        // "entero" y "real" usan los nombres TIPO_ENTERO / TIPO_REAL en vez
        // de reutilizar ENTERO (101) / REAL (102). Esos dos ya existen para
        // los LITERALES numéricos que reconoce el autómata (p.ej. "123" o
        // "3.14"). Si la palabra reservada "entero" también se llamara
        // "ENTERO", el analizador sintáctico recibiría el mismo Tipo_Token
        // tanto para el literal "123" como para la palabra reservada
        // "entero" en "definir x como entero;", sin forma de distinguirlos
        // a partir del Token. Por eso se usan nombres distintos. Si tu
        // analizador sintáctico necesita otro nombre, son solo estas dos
        // constantes las que hay que cambiar.
        // ------------------------------------------------------------------
        public const string Algoritmo       = "ALGORITMO";      // 200
        public const string FinAlgoritmo    = "FINALGORITMO";   // 201
        public const string Definir         = "DEFINIR";        // 202
        public const string Como            = "COMO";           // 203
        public const string TipoEntero      = "TIPO_ENTERO";    // 204 (palabra reservada "entero")
        public const string TipoReal        = "TIPO_REAL";      // 205 (palabra reservada "real")
        public const string Leer            = "LEER";           // 206
        public const string Escribir        = "ESCRIBIR";       // 207
        public const string Si              = "SI";             // 208
        public const string Entonces        = "ENTONCES";       // 209
        public const string Contrario       = "CONTRARIO";      // 210
        public const string FinSi           = "FINSI";          // 211
        public const string Mientras        = "MIENTRAS";       // 212
        public const string FinMientras     = "FINMIENTRAS";    // 213
    }

    /// <summary>
    /// NUEVO: tabla de palabras reservadas (lexema exacto -> Tipo_Token).
    /// Se consulta DESPUÉS de que el autómata ya reconoció un lexema
    /// completo como IDENTIFICADOR (letra seguida de letras/dígitos), sin
    /// tocar en absoluto la matriz de transiciones ni sus estados. La
    /// comparación es EXACTA y sensible a mayúsculas/minúsculas: "definir"
    /// coincide, pero "Definir", "DEFINIR" o "definirX" no, por lo que
    /// siguen siendo IDENTIFICADOR.
    /// </summary>
    public static class PalabrasReservadas
    {
        public static readonly Dictionary<string, string> Tabla = new Dictionary<string, string>
        {
            { "algoritmo",     TokenTypes.Algoritmo },
            { "finalgoritmo",  TokenTypes.FinAlgoritmo },
            { "definir",       TokenTypes.Definir },
            { "como",          TokenTypes.Como },
            { "entero",        TokenTypes.TipoEntero },
            { "real",          TokenTypes.TipoReal },
            { "leer",          TokenTypes.Leer },
            { "escribir",      TokenTypes.Escribir },
            { "si",            TokenTypes.Si },
            { "entonces",      TokenTypes.Entonces },
            { "contrario",     TokenTypes.Contrario },
            { "finsi",         TokenTypes.FinSi },
            { "mientras",      TokenTypes.Mientras },
            { "finmientras",   TokenTypes.FinMientras },
        };
    }

    // ------------------------------------------------------------------
    // Nombres EXACTOS de errores, tal como aparecen en la matriz
    // (columnas NUMERO_ERROR / ERROR, filas 25-29). Se conservan tal
    // cual, incluyendo la errata "CARCTER" (sin la primera A) y el
    // nombre con espacios "COMENTARIO MULTILINEA SIN CERRAR", porque
    // la instrucción es no inventar/alterar lo que trae la matriz.
    // ------------------------------------------------------------------
    public static class ErrorTypes
    {
        public const string RealMalformado                       = "REAL_MALFORMADO";                    // 500
        public const string CaracterDespuesDeBackslashInvalido   = "CARCTER_DESPUES_DE_\\_INVALIDO";      // 501 (tal cual la matriz)
        public const string ComentarioMultilineaSinCerrar        = "COMENTARIO MULTILINEA SIN CERRAR";    // 502 (tal cual la matriz)
        public const string CaracterInvalido                     = "CARACTER_INVALIDO";                   // 503
        public const string StringSinCerrar                      = "STRING_SIN_CERRAR";                   // 504
    }

    /// <summary>
    /// Representa un error léxico detectado durante el análisis.
    /// </summary>
    public class LexicalError
    {
        public string TipoError { get; }
        public string Lexema { get; }
        public int Fila { get; }
        public int Columna { get; }

        public LexicalError(string tipoError, string lexema, int fila, int columna)
        {
            TipoError = tipoError;
            Lexema = lexema;
            Fila = fila;
            Columna = columna;
        }
    }

    /// <summary>
    /// Clasificación de un símbolo de entrada según las COLUMNAS de la
    /// matriz de transiciones (fila 2 de la hoja de cálculo):
    /// L, D, ., /, &lt;, &gt;, -, +, *, =, \, (, ), ', ; (columna sin
    /// etiqueta = "Columna 16", que corresponde al punto y coma, el
    /// único carácter de un solo símbolo que faltaba en el encabezado),
    /// \n, \r, \r\n, tab, espacio, eof.
    ///
    /// "Other" (Otro) se agrega para cualquier carácter que NO esté
    /// contemplado por ninguna columna de la matriz (por ejemplo '_',
    /// '{', '"', '#', dígitos ya cubiertos, etc.). Ver la nota de
    /// "AMBIGÜEDAD / SUPUESTO" en Lexer() más abajo.
    /// </summary>
    public enum CharClass
    {
        Letter, Digit, Dot, Slash, Less, Greater, Minus, Plus, Star, Equal,
        Backslash, LParen, RParen, Quote, Semicolon, Comma,
        NewlineLF, NewlineCR, NewlineCRLF, Tab, Space,
        Other, Eof
    }

    internal enum TKind { State, TokenAccept, ErrorAccept, EofAccept }

    /// <summary>
    /// Una celda de la matriz de transiciones.
    ///   - State:       pasar al estado indicado, consumiendo el símbolo actual
    ///                   (así es como se construye el lexema carácter a carácter).
    ///   - TokenAccept:  se reconoció un token válido. "Consume" indica si el
    ///                   símbolo que disparó la transición forma parte del
    ///                   lexema (p.ej. el '=' de ">=") o si NO pertenece al
    ///                   token y debe hacerse RETRACT para que sea reprocesado
    ///                   como el inicio del siguiente token (p.ej. la letra
    ///                   que sigue a un identificador ya completo).
    ///   - ErrorAccept:  se detectó un error léxico. Mismo significado de
    ///                   "Consume" que en TokenAccept.
    ///   - EofAccept:    se alcanzó el verdadero fin de archivo estando en un
    ///                   estado que la matriz marca explícitamente como "EOF"
    ///                   (Q0 y Q7; ver también la nota sobre Q6 más abajo):
    ///                   se descarta cualquier lexema parcial (p.ej. un
    ///                   comentario) y se emite el token EOF.
    /// </summary>
    internal readonly struct Transition
    {
        public readonly TKind Kind;
        public readonly int TargetState;
        public readonly string? Name;
        public readonly bool Consume;

        private Transition(TKind kind, int targetState, string? name, bool consume)
        {
            Kind = kind;
            TargetState = targetState;
            Name = name;
            Consume = consume;
        }

        public static Transition St(int n) => new Transition(TKind.State, n, null, true);
        public static Transition Tok(string name, bool consume) => new Transition(TKind.TokenAccept, -1, name, consume);
        public static Transition Err(string name, bool consume) => new Transition(TKind.ErrorAccept, -1, name, consume);
        public static Transition EofT() => new Transition(TKind.EofAccept, -1, null, false);
    }

    /// <summary>
    /// Analizador léxico basado íntegramente en la matriz de transiciones
    /// proporcionada (archivo matriz.xlsx, hoja "Hoja 1"). Estados Q0..Q15
    /// (filas 3-18 de la hoja) se numeran 0..15 tal como aparecen.
    /// </summary>
    public class Lexer
    {
        private readonly string _source;
        private int _pos;
        private int _row;
        private int _col;

        // "Snapshot" tomado justo antes de leer un símbolo, usado por
        // Retract() para "devolver" ese símbolo a la entrada.
        private int _snapPos, _snapRow, _snapCol;

        private readonly Dictionary<int, Dictionary<CharClass, Transition>> _matrix;

        public Lexer(string sourceCode)
        {
            _source = sourceCode;
            _pos = 0;
            _row = 1;
            _col = 1;
            _matrix = BuildMatrix();
        }

        // ================================================================
        // MATRIZ DE TRANSICIONES
        // ================================================================
        // Cada fila se construye con Row(valorPorDefecto, excepciones...).
        // El "valor por defecto" reproduce el valor MAYORITARIO que tiene
        // esa fila en la hoja de cálculo (el mismo número repetido en casi
        // todas las columnas); las excepciones son las columnas puntuales
        // cuyo valor difiere de ese valor mayoritario. Esto es exactamente
        // lo que hay en la matriz, solo que expresado de forma compacta.
        //
        // Fue necesario decidir, para cada aceptación (token o error), si
        // el carácter que disparó la transición se CONSUME (queda dentro
        // del lexema) o se hace RETRACT (no pertenece al token, se
        // "regresa" para ser leído de nuevo como inicio del siguiente
        // token). La matriz no tiene una columna explícita para esto, así
        // que se dedujo de su propia estructura con la siguiente regla,
        // aplicada de manera consistente en todos los estados:
        //
        //   * Si la aceptación ocurre en el estado inicial Q0 (un solo
        //     carácter = un token completo, p.ej. '+', '(', ';'), el
        //     carácter SIEMPRE se consume (no habría nada que retractar).
        //   * Si la aceptación ocurre en un estado intermedio y el valor
        //     de esa columna es el valor MAYORITARIO de la fila (es decir,
        //     "cualquier otro carácter" termina el token), el carácter NO
        //     pertenece al token: se hace RETRACT (p.ej. la letra que
        //     sigue a un ENTERO ya completo).
        //   * Si la aceptación ocurre en un estado intermedio pero el
        //     valor es DISTINTO al mayoritario de esa fila (una columna
        //     "especial"), el carácter sí forma parte del lexema porque
        //     completa un token más específico (p.ej. el '=' que
        //     convierte '>' en ">=", o la comilla que cierra un CADENA):
        //     se CONSUME.
        //
        // Esta regla se aplicó celda por celda contra el archivo original;
        // los comentarios "// fila N =" junto a cada entrada indican la
        // fila real de la hoja de cálculo para poder auditarlo.
        // ================================================================
        private static Dictionary<int, Dictionary<CharClass, Transition>> BuildMatrix()
        {
            var m = new Dictionary<int, Dictionary<CharClass, Transition>>();

            // ---------------- Estado 0 (Q0) - fila 3 ----------------
            // Estado inicial: cada columna dispara algo distinto, así que
            // aquí se listan TODAS las clases de forma explícita (no hay
            // "valor mayoritario" real en esta fila).
            m[0] = Row(
                Transition.Err(ErrorTypes.CaracterInvalido, true), // valor por defecto = "Other" (ver nota de supuesto abajo)
                (CharClass.Letter,      Transition.St(1)),                                   // C3 = 1
                (CharClass.Digit,       Transition.St(2)),                                   // D3 = 2
                (CharClass.Dot,         Transition.Err(ErrorTypes.CaracterInvalido, true)),  // E3 = 503
                (CharClass.Slash,       Transition.St(5)),                                   // F3 = 5
                (CharClass.Less,        Transition.St(13)),                                  // G3 = 13
                (CharClass.Greater,     Transition.St(12)),                                  // H3 = 12
                (CharClass.Minus,       Transition.Tok(TokenTypes.Menos, true)),             // I3 = 105
                (CharClass.Plus,        Transition.Tok(TokenTypes.Suma, true)),              // J3 = 104
                (CharClass.Star,        Transition.Tok(TokenTypes.Multiplicacion, true)),    // K3 = 106
                (CharClass.Equal,       Transition.Tok(TokenTypes.Igual, true)),             // L3 = 107
                (CharClass.Backslash,   Transition.St(8)),                                   // M3 = 8
                (CharClass.LParen,      Transition.Tok(TokenTypes.ParentesisIzq, true)),     // N3 = 114
                (CharClass.RParen,      Transition.Tok(TokenTypes.ParentesisDer, true)),     // O3 = 115
                (CharClass.Quote,       Transition.St(14)),                                  // P3 = 14
                (CharClass.Semicolon,   Transition.Tok(TokenTypes.PuntoComa, true)),         // "Columna 16" = 117
                (CharClass.NewlineLF,   Transition.St(0)),                                   // R3 = 0
                (CharClass.NewlineCR,   Transition.St(0)),                                   // S3 = 0
                (CharClass.NewlineCRLF, Transition.St(0)),                                   // T3 = 0
                (CharClass.Tab,         Transition.St(0)),                                   // U3 = 0
                (CharClass.Space,       Transition.St(0)),                                   // V3 = 0
                (CharClass.Comma,       Transition.Tok(TokenTypes.Coma, true)),         
                (CharClass.Eof,         Transition.EofT())                                   // W3 = "EOF"
                
            );

            // ---------------- Estado 1 (Q1) - identificador - fila 4 ----------------
            // Mayoría = 100 (IDENTIFICADOR, retract). Excepciones: letra y dígito
            // siguen construyendo el identificador (C4=1, D4=1).
            m[1] = Row(
                Transition.Tok(TokenTypes.Identificador, false),
                (CharClass.Letter, Transition.St(1)),
                (CharClass.Digit,  Transition.St(1))
            );

            // ---------------- Estado 2 (Q2) - entero - fila 5 ----------------
            // Mayoría = 101 (ENTERO, retract). D5=2 (sigue leyendo dígitos),
            // E5=3 (un punto abre la posibilidad de número real -> estado 3).
            m[2] = Row(
                Transition.Tok(TokenTypes.Entero, false),
                (CharClass.Digit, Transition.St(2)),
                (CharClass.Dot,   Transition.St(3))
            );

            // ---------------- Estado 3 (Q3) - "digitos." esperando dígito - fila 6 ----------------
            // Mayoría = 500 (REAL_MALFORMADO, retract: el carácter inválido no
            // pertenece al número, se reprocesa aparte). D6=4 (dígito -> real válido).
            m[3] = Row(
                Transition.Err(ErrorTypes.RealMalformado, false),
                (CharClass.Digit, Transition.St(4))
            );

            // ---------------- Estado 4 (Q4) - real con >=1 decimal - fila 7 ----------------
            // Mayoría = 102 (REAL, retract). D7=4 (sigue leyendo decimales).
            m[4] = Row(
                Transition.Tok(TokenTypes.Real, false),
                (CharClass.Digit, Transition.St(4))
            );

            // ---------------- Estado 5 (Q5) - un solo '/' - fila 8 ----------------
            // Mayoría = 103 (DIVISION, retract). F8=6 (segundo '/' -> comentario de línea).
            m[5] = Row(
                Transition.Tok(TokenTypes.Division, false),
                (CharClass.Slash, Transition.St(6))
            );

            // ---------------- Estado 6 (Q6) - se acaba de leer "//" - fila 9 ----------------
            // Mayoría = 7 (pasa a "dentro del comentario"). Saltos de línea (R,S,T = 0)
            // cierran el comentario inmediatamente (se descarta, vuelve a Q0).
            //
            // *** AMBIGÜEDAD DETECTADA Y RESUELTA ***
            // La celda W9 (columna EOF) vale 7.0 en la matriz, es decir, literalmente
            // dice "ir al estado 7" al llegar EOF. Pero en el estado 7 ya no habría
            // ningún carácter más que leer, así que seguir esa instrucción al pie de
            // la letra provocaría un bucle sin poder avanzar. Todas las demás filas
            // "en construcción" (Q1..Q5, Q12, Q13) sí usan, en su columna EOF, un
            // valor terminal (un número de token/error) en vez de otro estado; y el
            // estado 7 (que representa la misma situación un carácter más tarde)
            // usa el valor especial "EOF" para decir "cerrar el comentario y emitir
            // el token EOF". Se interpreta la celda W9 como una omisión y se resuelve
            // tratándola exactamente igual que W10 (estado 7): al llegar EOF recién
            // abierto el comentario de línea, se descarta y se emite EOF.
            m[6] = Row(
                Transition.St(7),
                (CharClass.NewlineLF,   Transition.St(0)),
                (CharClass.NewlineCR,   Transition.St(0)),
                (CharClass.NewlineCRLF, Transition.St(0)),
                (CharClass.Eof,         Transition.EofT())   // <- ambigüedad resuelta (ver nota arriba); la matriz decía "7"
            );

            // ---------------- Estado 7 (Q7) - dentro de comentario de línea - fila 10 ----------------
            // Mayoría = 7 (loop). Saltos de línea cierran (-> 0). EOF = "EOF" literal.
            m[7] = Row(
                Transition.St(7),
                (CharClass.NewlineLF,   Transition.St(0)),
                (CharClass.NewlineCR,   Transition.St(0)),
                (CharClass.NewlineCRLF, Transition.St(0)),
                (CharClass.Eof,         Transition.EofT())
            );

            // ---------------- Estado 8 (Q8) - se leyó '\', esperando '*' - fila 11 ----------------
            // Mayoría = 501 (CARCTER_DESPUES_DE_\_INVALIDO, retract: el carácter
            // inválido se regresa y se procesa como un token aparte, tal como pide
            // el enunciado: "manéjalo como tokens separados"). K11=9 ('*' abre el
            // comentario multilínea).
            m[8] = Row(
                Transition.Err(ErrorTypes.CaracterDespuesDeBackslashInvalido, false),
                (CharClass.Star, Transition.St(9))
            );

            // ---------------- Estado 9 (Q9) - se leyó "\*", primer carácter del cuerpo - fila 12 ----------------
            // Mayoría = 10: CUALQUIER carácter (incluido otro '*') pasa al estado 10.
            // Es decir, el primer carácter después de abrir el comentario nunca se
            // interpreta como el inicio de un posible cierre. EOF = 502 (sin cerrar).
            m[9] = Row(
                Transition.St(10),
                (CharClass.Eof, Transition.Err(ErrorTypes.ComentarioMultilineaSinCerrar, false))
            );

            // ---------------- Estado 10 (Q10) - cuerpo del comentario - fila 13 ----------------
            // Mayoría = 10 (loop). K13=11 ('*' -> posible inicio de cierre "*\").
            // EOF = 502 (sin cerrar).
            m[10] = Row(
                Transition.St(10),
                (CharClass.Star, Transition.St(11)),
                (CharClass.Eof,  Transition.Err(ErrorTypes.ComentarioMultilineaSinCerrar, false))
            );

            // ---------------- Estado 11 (Q11) - se leyó '*' dentro del comentario - fila 14 ----------------
            // Mayoría = 10 (no era el cierre; se vuelve al cuerpo, incluso si el
            // carácter es otro '*'). M14=0 ('\' SÍ cierra: descarta y vuelve a Q0).
            // EOF = 502 (sin cerrar).
            m[11] = Row(
                Transition.St(10),
                (CharClass.Backslash, Transition.St(0)),
                (CharClass.Eof,       Transition.Err(ErrorTypes.ComentarioMultilineaSinCerrar, false))
            );

            // ---------------- Estado 12 (Q12) - se leyó '>' - fila 15 ----------------
            // Mayoría = 108 (MAYOR_QUE, retract). L15=109 ('=' completa ">=", se consume).
            m[12] = Row(
                Transition.Tok(TokenTypes.MayorQue, false),
                (CharClass.Equal, Transition.Tok(TokenTypes.MayorIgual, true))
            );

            // ---------------- Estado 13 (Q13) - se leyó '<' - fila 16 ----------------
            // Mayoría = 110 (MENOR_QUE, retract). H16=113 ("<>" = DIFERENTE),
            // I16=111 ("<-" = ASIGNACION), L16=112 ("<=" = MENOR_IGUAL). Los tres
            // consumen el segundo carácter porque completan un token específico.
            m[13] = Row(
                Transition.Tok(TokenTypes.MenorQue, false),
                (CharClass.Greater, Transition.Tok(TokenTypes.Diferente, true)),
                (CharClass.Minus,   Transition.Tok(TokenTypes.Asignacion, true)),
                (CharClass.Equal,   Transition.Tok(TokenTypes.MenorIgual, true))
            );

            // ---------------- Estado 14 (Q14) - cadena recién abierta - fila 17 ----------------
            // Mayoría = 15 (pasa a "cuerpo de cadena"). P17=116 (comilla de cierre
            // inmediata = cadena vacía, se consume). Saltos de línea y EOF = 504
            // (STRING_SIN_CERRAR); los saltos de línea se retractan para que la
            // fila/columna se sigan contando de forma normal en el siguiente token.
            m[14] = Row(
                Transition.St(15),
                (CharClass.Quote,       Transition.Tok(TokenTypes.Cadena, true)),
                (CharClass.NewlineLF,   Transition.Err(ErrorTypes.StringSinCerrar, false)),
                (CharClass.NewlineCR,   Transition.Err(ErrorTypes.StringSinCerrar, false)),
                (CharClass.NewlineCRLF, Transition.Err(ErrorTypes.StringSinCerrar, false)),
                (CharClass.Eof,         Transition.Err(ErrorTypes.StringSinCerrar, false))
            );

            // ---------------- Estado 15 (Q15) - cuerpo de cadena - fila 18 ----------------
            // Idéntica a la fila 17 (Q14): mayoría = 15 (loop), P18=116 (cierre),
            // saltos de línea/EOF = 504 (STRING_SIN_CERRAR).
            m[15] = Row(
                Transition.St(15),
                (CharClass.Quote,       Transition.Tok(TokenTypes.Cadena, true)),
                (CharClass.NewlineLF,   Transition.Err(ErrorTypes.StringSinCerrar, false)),
                (CharClass.NewlineCR,   Transition.Err(ErrorTypes.StringSinCerrar, false)),
                (CharClass.NewlineCRLF, Transition.Err(ErrorTypes.StringSinCerrar, false)),
                (CharClass.Eof,         Transition.Err(ErrorTypes.StringSinCerrar, false))
            );

            return m;
        }

        /// <summary>
        /// Construye una fila de la matriz: aplica "valorPorDefecto" a las 22
        /// clases de carácter y luego sobreescribe con las excepciones dadas.
        /// </summary>
        private static Dictionary<CharClass, Transition> Row(
            Transition valorPorDefecto,
            params (CharClass clase, Transition transicion)[] excepciones)
        {
            var dict = new Dictionary<CharClass, Transition>();
            foreach (CharClass c in Enum.GetValues<CharClass>())
            {
                dict[c] = valorPorDefecto;
            }
            foreach (var (clase, transicion) in excepciones)
            {
                dict[clase] = transicion;
            }
            return dict;
        }

        // ================================================================
        // LECTURA / CLASIFICACIÓN DE SÍMBOLOS DE ENTRADA
        // ================================================================
        //
        // NOTA sobre \r, \n y \r\n: la matriz tiene TRES columnas distintas
        // para saltos de línea (\n, \r y \r\n), lo cual solo tiene sentido
        // si el "símbolo" que entra a la matriz ya viene clasificado como
        // una de esas tres opciones (y no como caracteres sueltos). Por eso
        // ReadSymbol() hace un "lookahead" de un carácter: si ve '\r'
        // seguido de '\n', consume AMBOS como un solo símbolo NewlineCRLF;
        // si no, un '\r' suelto es NewlineCR y un '\n' suelto es NewlineLF.
        // Esto evita, por ejemplo, contar dos saltos de línea por cada fin
        // de línea estilo Windows.
        private (CharClass cls, string raw) ReadSymbol()
        {
            _snapPos = _pos;
            _snapRow = _row;
            _snapCol = _col;

            if (_pos >= _source.Length)
            {
                return (CharClass.Eof, string.Empty);
            }

            char c = _source[_pos];
            CharClass cls;
            string raw;
            int consumeChars;

            if (c == '\r')
            {
                if (_pos + 1 < _source.Length && _source[_pos + 1] == '\n')
                {
                    cls = CharClass.NewlineCRLF; raw = "\r\n"; consumeChars = 2;
                }
                else
                {
                    cls = CharClass.NewlineCR; raw = "\r"; consumeChars = 1;
                }
            }
            else if (c == '\n') { cls = CharClass.NewlineLF; raw = "\n"; consumeChars = 1; }
            else if (c == '\t') { cls = CharClass.Tab; raw = "\t"; consumeChars = 1; }
            else if (c == ' ') { cls = CharClass.Space; raw = " "; consumeChars = 1; }
            else if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z'))
            {
                cls = CharClass.Letter; raw = c.ToString(); consumeChars = 1;
            }
            else if (c >= '0' && c <= '9') { cls = CharClass.Digit; raw = c.ToString(); consumeChars = 1; }
            else if (c == '.') { cls = CharClass.Dot; raw = "."; consumeChars = 1; }
            else if (c == '/') { cls = CharClass.Slash; raw = "/"; consumeChars = 1; }
            else if (c == '<') { cls = CharClass.Less; raw = "<"; consumeChars = 1; }
            else if (c == '>') { cls = CharClass.Greater; raw = ">"; consumeChars = 1; }
            else if (c == '-') { cls = CharClass.Minus; raw = "-"; consumeChars = 1; }
            else if (c == '+') { cls = CharClass.Plus; raw = "+"; consumeChars = 1; }
            else if (c == '*') { cls = CharClass.Star; raw = "*"; consumeChars = 1; }
            else if (c == '=') { cls = CharClass.Equal; raw = "="; consumeChars = 1; }
            else if (c == '\\') { cls = CharClass.Backslash; raw = "\\"; consumeChars = 1; }
            else if (c == '(') { cls = CharClass.LParen; raw = "("; consumeChars = 1; }
            else if (c == ')') { cls = CharClass.RParen; raw = ")"; consumeChars = 1; }
            else if (c == '\'') { cls = CharClass.Quote; raw = "'"; consumeChars = 1; }
            else if (c == ';') { cls = CharClass.Semicolon; raw = ";"; consumeChars = 1; }
            else if (c == ',') { cls = CharClass.Comma; raw = ","; consumeChars = 1; }
            else { cls = CharClass.Other; raw = c.ToString(); consumeChars = 1; }

            _pos += consumeChars;
            if (cls == CharClass.NewlineLF || cls == CharClass.NewlineCR || cls == CharClass.NewlineCRLF)
            {
                _row += 1;
                _col = 1;
            }
            else
            {
                _col += consumeChars;
            }

            return (cls, raw);
        }

        /// <summary>
        /// RETRACT: "devuelve" a la entrada el último símbolo leído (el
        /// leído en la llamada a ReadSymbol() inmediatamente anterior),
        /// restaurando posición, fila y columna al estado previo a esa
        /// lectura. Se usa cada vez que la matriz indica que el carácter
        /// que se acaba de leer NO pertenece al token actual y debe
        /// volver a procesarse como el inicio del siguiente token (por
        /// ejemplo, el espacio que termina un identificador).
        /// </summary>
        private void Retract()
        {
            _pos = _snapPos;
            _row = _snapRow;
            _col = _snapCol;
        }

        // ================================================================
        // BUCLE PRINCIPAL DEL ANALIZADOR
        // ================================================================
        public (List<Token> Tokens, List<LexicalError> Errores) Tokenize()
        {
            var tokens = new List<Token>();
            var errores = new List<LexicalError>();

            int state = 0;
            var lexeme = new StringBuilder();
            int startRow = _row;
            int startCol = _col;

            while (true)
            {
                // Mientras estemos en Q0 (ningún carácter del próximo token
                // leído todavía), la posición de inicio se va actualizando.
                // Esto cubre tanto el arranque normal como los casos en que
                // se acaban de saltar espacios/tabs/saltos de línea o de
                // descartar un comentario recién cerrado.
                if (state == 0)
                {
                    startRow = _row;
                    startCol = _col;
                }

                var (cls, raw) = ReadSymbol();
                Transition trans = _matrix[state][cls];

                switch (trans.Kind)
                {
                    case TKind.State:
                        if (trans.TargetState == 0)
                        {
                            // Volver a Q0 en medio del análisis solo ocurre al
                            // saltar espacios en blanco o al cerrarse un
                            // comentario (de línea o multilínea). Los
                            // comentarios NO son tokens (sección 5 del
                            // enunciado), así que lo acumulado se descarta.
                            lexeme.Clear();
                            state = 0;
                        }
                        else
                        {
                            lexeme.Append(raw);
                            state = trans.TargetState;
                        }
                        break;

                    case TKind.TokenAccept:
                        if (trans.Consume) lexeme.Append(raw);
                        else Retract();

                        // -------- NUEVO: reconocimiento de palabras reservadas --------
                        // El autómata no se toca: sigue reconociendo cualquier letra
                        // seguida de letras/dígitos como IDENTIFICADOR exactamente
                        // igual que antes (ver fila del estado 1 en BuildMatrix). Lo
                        // único que se agrega es esta consulta POSTERIOR, una vez que
                        // el lexema ya quedó completo: si el token aceptado es un
                        // IDENTIFICADOR, se compara el lexema EXACTO contra la tabla
                        // de palabras reservadas. Si hay coincidencia, se cambia el
                        // Tipo_Token final; si no, se conserva IDENTIFICADOR. Como la
                        // comparación es por el lexema completo (no por prefijo),
                        // "definirX" nunca coincide con "definir".
                        string lexemaFinal = lexeme.ToString();
                        string tipoFinal = trans.Name!;
                        if (tipoFinal == TokenTypes.Identificador &&
                            PalabrasReservadas.Tabla.TryGetValue(lexemaFinal, out string? tipoReservado))
                        {
                            tipoFinal = tipoReservado;
                        }
                        // ---------------------------------------------------------------

                        tokens.Add(new Token(tipoFinal, lexemaFinal, startRow, startCol));
                        state = 0;
                        lexeme.Clear();
                        break;

                    case TKind.ErrorAccept:
                        if (trans.Consume) lexeme.Append(raw);
                        else Retract();
                        var lexemaError = lexeme.Length > 0 ? lexeme.ToString() : raw;
                        var err = new LexicalError(trans.Name!, lexemaError, startRow, startCol);
                        errores.Add(err);
                        ReportarErrorEnConsola(err);
                        state = 0;
                        lexeme.Clear();
                        break;

                    case TKind.EofAccept:
                        // Se alcanzó el fin real del archivo (directamente en
                        // Q0, o tras descartar un comentario que llegó hasta
                        // EOF sin más contenido). Se emite el token EOF y se
                        // termina el análisis.
                        tokens.Add(new Token(TokenTypes.Eof, string.Empty, _row, _col));
                        return (tokens, errores);
                }
            }
        }

        // ================================================================
        // NUEVO: API pensada para el analizador sintáctico.
        // ================================================================
        // Tokenize() no se toca: sigue existiendo tal cual, por si en algún
        // momento también se necesita la lista de errores léxicos. Este
        // método es un envoltorio delgado que corre el mismo análisis y
        // devuelve ÚNICAMENTE la List<Token>, en el mismo orden de
        // aparición en el código fuente (incluye el token EOF al final,
        // que muchos parsers descendentes usan como marca de "fin de
        // entrada"; si tu parser no lo necesita, basta con ignorarlo o
        // quitarlo con tokens.RemoveAt(tokens.Count - 1)).
        //
        //     Archivo -> new Lexer(codigo).ObtenerTokens() -> List<Token> -> Parser
        // ================================================================
        public List<Token> ObtenerTokens()
        {
            var (tokens, _) = Tokenize();
            return tokens;
        }

        private static void ReportarErrorEnConsola(LexicalError err)
        {
            Console.WriteLine(
                $"[ERROR LÉXICO] Tipo: {err.TipoError} | Lexema: \"{err.Lexema}\" | Fila: {err.Fila} | Columna: {err.Columna}");
        }
    }
}