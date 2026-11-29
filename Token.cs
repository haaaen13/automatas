    namespace LexerProject
    {
        /// <summary>
        /// Representa un token reconocido por el analizador léxico.
        /// Atributos exactamente como los pide el enunciado:
        ///   - Tipo_Token: tipo del token (IDENTIFICADOR, ENTERO, REAL, etc.)
        ///   - Lexema: cadena exacta de caracteres reconocida
        ///   - Fila: línea en la que COMENZÓ el lexema
        ///   - Columna: columna en la que COMENZÓ el lexema
        ///   - Tipo_Dato: lo llena el análisis semántico (null para los tokens
        ///     que no llevan tipo: palabras reservadas, operadores, cadenas...)
        /// </summary>
        public class Token
        {
            public string Tipo_Token { get; set; }
            public string Lexema { get; set; }
            public int Fila { get; set; }
            public int Columna { get; set; }
            public TipoDato? Tipo_Dato { get; set; }

            public Token(string tipoToken, string lexema, int fila, int columna)
            {
                Tipo_Token = tipoToken;
                Lexema = lexema;
                Fila = fila;
                Columna = columna;
            }

            public override string ToString()
            {
                return $"{Tipo_Token,-18} {Lexema,-20} {Fila,-6} {Columna,-6}";
            }
        }
    }
