#nullable enable
using System;
using System.Collections.Generic;

namespace LexerProject
{
    /// <summary>Nombres de los tres tipos de error sintáctico que maneja el Parser.</summary>
    public static class TiposErrorSintactico
    {
        public const string TokenInesperado    = "TOKEN INESPERADO";
        public const string FaltaSimbolo       = "FALTA DE SIMBOLO ESPERADO";
        public const string CierreNoCoincidente = "CIERRE NO COINCIDENTE";
    }

    /// <summary>Un error sintáctico registrado por el Parser.</summary>
    public class ErrorSintactico
    {
        public string Tipo { get; }
        public string Esperado { get; }
        public string Encontrado { get; }
        public string Lexema { get; }
        public int Fila { get; }
        public int Columna { get; }

        public ErrorSintactico(string tipo, string esperado, string encontrado, string lexema, int fila, int columna)
        {
            Tipo = tipo;
            Esperado = esperado;
            Encontrado = encontrado;
            Lexema = lexema;
            Fila = fila;
            Columna = columna;
        }

        public override string ToString()
        {
            string lex = string.IsNullOrEmpty(Lexema) ? "<EOF>" : Lexema;
            return "[ERROR SINTÁCTICO]" + Environment.NewLine +
                   $"Tipo: {Tipo}" + Environment.NewLine +
                   $"Esperado: {Esperado}" + Environment.NewLine +
                   $"Encontrado: {Encontrado}" + Environment.NewLine +
                   $"Lexema: \"{lex}\"" + Environment.NewLine +
                   $"Fila: {Fila}" + Environment.NewLine +
                   $"Columna: {Columna}";
        }
    }

    /// <summary>
    /// Analizador sintáctico descendente recursivo.
    ///
    ///     Archivo -> Lexer -> List&lt;Token&gt; -> Parser -> AST
    ///
    /// Solo hace análisis sintáctico y construcción del AST reducido; no hay
    /// ninguna comprobación semántica (declaración previa, tipos, etc.).
    ///
    /// Gramática (BNF):
    ///   programa        -> algoritmo id declaraciones instrucciones finalgoritmo
    ///   declaraciones   -> declaracion declaraciones | ε
    ///   declaracion     -> definir listaId como tipo ;
    ///   tipo            -> entero | real
    ///   listaId         -> id restoLista
    ///   restoLista      -> , id restoLista | ε
    ///   instrucciones   -> instruccion instrucciones | ε
    ///   instruccion     -> asignacion | condicional | cicloMientras | entrada | salida
    ///   asignacion      -> id <- expresion ;
    ///   condicional     -> si condicion entonces instrucciones opcionalContrario finsi
    ///   opcionalContrario -> contrario instrucciones | ε
    ///   cicloMientras   -> mientras condicion instrucciones finmientras
    ///   entrada         -> leer ( id ) ;
    ///   salida          -> escribir ( listaSalida ) ;
    ///   listaSalida     -> elemSalida restoSalida
    ///   restoSalida     -> , elemSalida restoSalida | ε
    ///   elemSalida      -> cadena | expresion
    ///   condicion       -> expresion opRel expresion
    ///   opRel           -> < | <= |> | >= | = | <>
    ///   expresion       -> termino { (+ | -) termino }
    ///   termino         -> factor  { (* | /) factor }
    ///   factor          -> ( expresion ) | id | entero | real
    /// </summary>
    public class Parser
    {
        // ------------------------------------------------------------
        // Estado
        // ------------------------------------------------------------
        private readonly List<Token> _tokens;
        private int _pos;
        private readonly List<ErrorSintactico> _errores = new List<ErrorSintactico>();

        // Pila de bloques abiertos (PROGRAMA, SI, MIENTRAS). Permite saber a
        // qué bloque pertenece un cierre y así NO consumirlo si es de un
        // bloque exterior.
        private sealed class Bloque
        {
            public string Cierre { get; }
            public bool AceptaContrario { get; set; }
            public Bloque(string cierre, bool aceptaContrario = false)
            {
                Cierre = cierre;
                AceptaContrario = aceptaContrario;
            }
        }
        private readonly List<Bloque> _bloques = new List<Bloque>();

        // Se lanza al detectar un error dentro de una instrucción/declaración/
        // encabezado y se atrapa en el punto de recuperación más cercano, que
        // descarta tokens hasta el conjunto de sincronización.
        private sealed class ErrorSintacticoException : Exception
        {
            public int FilaError { get; }
            public ErrorSintacticoException(int filaError) { FilaError = filaError; }
        }

        /// <summary>Errores sintácticos encontrados (en orden de aparición).</summary>
        public IReadOnlyList<ErrorSintactico> Errores => _errores;

        public bool HayErrores => _errores.Count > 0;

        /// <summary>Raíz del último AST generado por Analizar().</summary>
        public NodoAST? Arbol { get; private set; }

        public Parser(List<Token> tokens)
        {
            if (tokens == null) throw new ArgumentNullException(nameof(tokens));

            _tokens = new List<Token>(tokens);

            // El parser necesita el EOF como marca de fin; si la lista no lo
            // trae (p.ej. se le quitó), se agrega uno sintético.
            if (_tokens.Count == 0 || _tokens[_tokens.Count - 1].Tipo_Token != TokenTypes.Eof)
            {
                Token? ult = _tokens.Count > 0 ? _tokens[_tokens.Count - 1] : null;
                int fila = ult?.Fila ?? 1;
                int col = ult != null ? ult.Columna + ult.Lexema.Length : 1;
                _tokens.Add(new Token(TokenTypes.Eof, string.Empty, fila, col));
            }
        }

        /// <summary>
        /// Punto de entrada. Analiza TODOS los tokens (aunque haya errores)
        /// y devuelve la raíz del AST. Si HayErrores es true, el árbol es
        /// parcial (lo que se pudo reconocer) y no debería pasarse al
        /// análisis semántico.
        /// </summary>
        public NodoAST Analizar()
        {
            _pos = 0;
            _errores.Clear();
            _bloques.Clear();

            Arbol = Programa();
            return Arbol;
        }

        // ============================================================
        // Utilidades de acceso a tokens
        // ============================================================
        private Token Actual => _tokens[_pos];
        private Token? Anterior => _pos > 0 ? _tokens[_pos - 1] : null;
        private bool Es(string tipo) => Actual.Tipo_Token == tipo;

        // Nunca avanza más allá del EOF.
        private Token Avanzar()
        {
            Token t = Actual;
            if (t.Tipo_Token != TokenTypes.Eof)
                _pos++;
            return t;
        }

        private static bool EsCierre(string tipo)
            => tipo == TokenTypes.FinSi || tipo == TokenTypes.FinMientras || tipo == TokenTypes.FinAlgoritmo;

        private Bloque BloqueActual => _bloques[_bloques.Count - 1];

        // ¿Algún bloque abierto (el actual o uno exterior) es dueño de este token?
        private bool PerteneceABloque(string tipo)
        {
            foreach (var b in _bloques)
            {
                if (b.Cierre == tipo) return true;
                if (tipo == TokenTypes.Contrario && b.AceptaContrario) return true;
            }
            return false;
        }

        // Fila de referencia para el SALTO virtual cuando FALTA un símbolo:
        // la del último token consumido. Si el token actual ya está en otra
        // fila, esa fila posterior es el punto de sincronización (y no se
        // pierde la siguiente línea). Al inicio del archivo se usa "la fila
        // anterior" a la del token actual.
        private int FilaFalta => Anterior?.Fila ?? (Actual.Fila - 1);

        // ============================================================
        // Errores y recuperación en modo pánico
        // ============================================================

        /// <summary>Registra el error y lo imprime en consola (no lanza nada).</summary>
        private void Reportar(string tipo, string esperado)
        {
            Token t = Actual;
            var err = new ErrorSintactico(tipo, esperado, t.Tipo_Token, t.Lexema, t.Fila, t.Columna);
            _errores.Add(err);
            Console.WriteLine(err);
            Console.WriteLine();
        }

        /// <summary>Registra el error y devuelve la excepción a lanzar (throw Fallar(...)).</summary>
        private ErrorSintacticoException Fallar(string tipo, string esperado, int filaError)
        {
            Reportar(tipo, esperado);
            return new ErrorSintacticoException(filaError);
        }

        /// <summary>
        /// Modo pánico: descarta tokens hasta un miembro del conjunto de
        /// sincronización { SALTO, EOF, FINSI, FINMIENTRAS, FINALGORITMO, PUNTO_COMA }.
        ///
        ///  - EOF: se detiene.
        ///  - SALTO (virtual): el Lexer no genera SALTO, así que se infiere
        ///    cuando el token actual está en una fila mayor que filaError.
        ///    Se detiene SIN consumir ese token (es el inicio de la siguiente línea).
        ///  - FINSI / FINMIENTRAS / FINALGORITMO: se detiene SIN consumirlos;
        ///    le corresponden al procedimiento que es dueño del bloque.
        ///  - PUNTO_COMA: se consume y se detiene (cierra la instrucción).
        ///  - consumirYParar (opcional): token propio de un encabezado
        ///    (p.ej. ENTONCES) que también se consume y detiene la recuperación.
        /// </summary>
        private void Sincronizar(int filaError, string? consumirYParar = null)
        {
            while (true)
            {
                Token t = Actual;
                string tipo = t.Tipo_Token;

                if (tipo == TokenTypes.Eof) return;
                if (t.Fila > filaError) return;
                if (EsCierre(tipo)) return;

                if (tipo == TokenTypes.PuntoComa || (consumirYParar != null && tipo == consumirYParar))
                {
                    Avanzar();
                    return;
                }

                Avanzar();
            }
        }

        /// <summary>
        /// Ejecuta una producción que devuelve una instrucción/declaración. Si
        /// falla, sincroniza y devuelve null (el elemento se descarta del AST,
        /// pero el análisis continúa). Garantiza progreso para evitar ciclos.
        /// </summary>
        private NodoAST? ConRecuperacion(Func<NodoAST?> produccion)
        {
            int inicio = _pos;
            try
            {
                return produccion();
            }
            catch (ErrorSintacticoException e)
            {
                Sincronizar(e.FilaError);
                if (_pos == inicio && !Es(TokenTypes.Eof) && !EsCierre(Actual.Tipo_Token))
                    Avanzar();
                return null;
            }
        }

        // ============================================================
        // Coincidencia de terminales
        // ============================================================

        /// <summary>Consume el token esperado o lanza FALTA DE SIMBOLO ESPERADO.</summary>
        private Token Coincidir(string tipo)
        {
            if (Es(tipo))
                return Avanzar();

            throw Fallar(TiposErrorSintactico.FaltaSimbolo, tipo, FilaFalta);
        }

        /// <summary>
        /// PUNTO_COMA de fin de declaración/instrucción. Si falta, se reporta
        /// y se sincroniza, pero NO se lanza excepción: el resto de la
        /// instrucción ya es válido y se conserva en el AST.
        /// </summary>
        private void ConsumirPuntoComa()
        {
            if (Es(TokenTypes.PuntoComa))
            {
                Avanzar();
                return;
            }

            Reportar(TiposErrorSintactico.FaltaSimbolo, TokenTypes.PuntoComa);
            Sincronizar(FilaFalta);
        }

        /// <summary>
        /// Cierre de un bloque (FINSI, FINMIENTRAS, FINALGORITMO).
        /// Si no aparece el cierre esperado se reporta CIERRE NO COINCIDENTE.
        /// Si lo que aparece es OTRO cierre que no pertenece a ningún bloque
        /// abierto, se asume que era el cierre equivocado de este bloque y se
        /// consume; si pertenece a un bloque exterior (o es EOF) NO se consume.
        /// </summary>
        private void ConsumirCierre(string cierre)
        {
            if (Es(cierre))
            {
                Avanzar();
                return;
            }

            Reportar(TiposErrorSintactico.CierreNoCoincidente, cierre);

            string encontrado = Actual.Tipo_Token;
            if (EsCierre(encontrado) && !PerteneceABloque(encontrado))
                Avanzar();
        }

        // ============================================================
        // PROGRAMA
        // ============================================================

        // programa -> algoritmo id declaraciones instrucciones finalgoritmo
        //
        // PROGRAMA
        // ├── IDENTIFICADOR
        // ├── DECLARACIONES
        // └── INSTRUCCIONES
        private NodoAST Programa()
        {
            Token inicio = Actual;
            NodoAST? id = null;

            // Encabezado: algoritmo id
            try
            {
                if (!Es(TokenTypes.Algoritmo))
                {
                    // Si el archivo ya arranca con una declaración o instrucción, la
                    // línea del encabezado simplemente no existe: no se descarta nada.
                    // En cualquier otro caso la primera línea es un encabezado dañado
                    // y se descarta completa (evita que sus tokens contaminen lo que sigue).
                    bool empiezaContenido = Es(TokenTypes.Definir) || Es(TokenTypes.Si) ||
                                            Es(TokenTypes.Mientras) || Es(TokenTypes.Leer) ||
                                            Es(TokenTypes.Escribir);
                    throw Fallar(TiposErrorSintactico.FaltaSimbolo, TokenTypes.Algoritmo,
                                 empiezaContenido ? Actual.Fila - 1 : Actual.Fila);
                }

                Avanzar();                                             // estructural
                id = NodoAST.Hoja(Coincidir(TokenTypes.Identificador));
            }
            catch (ErrorSintacticoException e)
            {
                Sincronizar(e.FilaError);
            }

            var programa = NodoAST.Construccion(TiposNodo.Programa, inicio.Fila, inicio.Columna);
            programa.Agregar(id);

            _bloques.Add(new Bloque(TokenTypes.FinAlgoritmo));
            try
            {
                programa.Agregar(Declaraciones());
                programa.Agregar(Instrucciones());
                ConsumirCierre(TokenTypes.FinAlgoritmo);               // estructural
            }
            finally
            {
                _bloques.RemoveAt(_bloques.Count - 1);
            }

            // Lo que aparezca después de FINALGORITMO no pertenece al programa.
            if (!Es(TokenTypes.Eof))
            {
                Reportar(TiposErrorSintactico.TokenInesperado, TokenTypes.Eof);
                while (!Es(TokenTypes.Eof))
                    Avanzar();
            }

            return programa;
        }

        // ============================================================
        // DECLARACIONES
        // ============================================================

        // declaraciones -> declaracion declaraciones | ε
        private NodoAST Declaraciones()
        {
            var secuencia = NodoAST.Construccion(TiposNodo.Declaraciones, Actual.Fila, Actual.Columna);

            while (Es(TokenTypes.Definir))
                secuencia.Agregar(ConRecuperacion(Declaracion));

            return secuencia;
        }

        // declaracion -> definir listaId como tipo ;
        //
        // DECLARACION
        // ├── IDENTIFICADOR ...
        // └── TIPO_ENTERO | TIPO_REAL
        private NodoAST Declaracion()
        {
            Token definir = Coincidir(TokenTypes.Definir);             // estructural
            var declaracion = NodoAST.Construccion(TiposNodo.Declaracion, definir.Fila, definir.Columna);

            foreach (var id in ListaId())
                declaracion.Agregar(id);

            Coincidir(TokenTypes.Como);                                // estructural
            declaracion.Agregar(Tipo());
            ConsumirPuntoComa();                                       // estructural

            return declaracion;
        }

        // tipo -> entero | real
        private NodoAST Tipo()
        {
            if (Es(TokenTypes.TipoEntero) || Es(TokenTypes.TipoReal))
                return NodoAST.Hoja(Avanzar());

            throw Fallar(TiposErrorSintactico.FaltaSimbolo,
                         TokenTypes.TipoEntero + " | " + TokenTypes.TipoReal,
                         FilaFalta);
        }

        // listaId -> id restoLista
        private List<NodoAST> ListaId()
        {
            var ids = new List<NodoAST> { NodoAST.Hoja(Coincidir(TokenTypes.Identificador)) };
            RestoLista(ids);
            return ids;
        }

        // restoLista -> , id restoLista | ε
        private void RestoLista(List<NodoAST> ids)
        {
            while (Es(TokenTypes.Coma))
            {
                Avanzar();                                             // estructural
                ids.Add(NodoAST.Hoja(Coincidir(TokenTypes.Identificador)));
            }
        }

        // ============================================================
        // INSTRUCCIONES
        // ============================================================

        // instrucciones -> instruccion instrucciones | ε
        //
        // INSTRUCCIONES
        // ├── instrucción
        // └── ...
        //
        // Termina en EOF o en un token que cierra el bloque actual (o uno
        // exterior). No existe un nodo INSTRUCCION por cada instrucción.
        private NodoAST Instrucciones()
        {
            var secuencia = NodoAST.Construccion(TiposNodo.Instrucciones, Actual.Fila, Actual.Columna);

            while (true)
            {
                string tipo = Actual.Tipo_Token;

                if (tipo == TokenTypes.Eof)
                    break;

                if (EsCierre(tipo) || tipo == TokenTypes.Contrario)
                {
                    // Cierra este bloque o uno exterior: el procedimiento dueño lo consume.
                    if (PerteneceABloque(tipo))
                        break;

                    if (tipo != TokenTypes.Contrario)
                    {
                        // Cierre que no pertenece a ningún bloque abierto.
                        // Dentro de SI/MIENTRAS lo maneja ConsumirCierre() del bloque
                        // actual; a nivel de programa se reporta, se descarta y se sigue.
                        if (_bloques.Count > 1)
                            break;

                        Reportar(TiposErrorSintactico.CierreNoCoincidente, BloqueActual.Cierre);
                        Avanzar();
                        continue;
                    }
                    // CONTRARIO sin SI que lo acepte: cae al despacho y se reporta como inesperado.
                }

                secuencia.Agregar(ConRecuperacion(Instruccion));
            }

            return secuencia;
        }

        // instruccion -> asignacion | condicional | cicloMientras | entrada | salida
        // No genera nodo propio: devuelve el nodo de la producción elegida.
        private NodoAST? Instruccion()
        {
            switch (Actual.Tipo_Token)
            {
                case TokenTypes.Identificador: return Asignacion();
                case TokenTypes.Si:            return Condicional();
                case TokenTypes.Mientras:      return CicloMientras();
                case TokenTypes.Leer:          return Entrada();
                case TokenTypes.Escribir:      return Salida();
                default:
                    throw Fallar(TiposErrorSintactico.TokenInesperado,
                                 string.Join(" | ", TokenTypes.Identificador, TokenTypes.Si,
                                             TokenTypes.Mientras, TokenTypes.Leer, TokenTypes.Escribir),
                                 Actual.Fila);
            }
        }

        // asignacion -> id <- expresion ;
        //
        // <-
        // ├── IDENTIFICADOR
        // └── expresión
        private NodoAST Asignacion()
        {
            Token id = Coincidir(TokenTypes.Identificador);
            Token operador = Coincidir(TokenTypes.Asignacion);
            NodoAST expresion = Expresion();
            ConsumirPuntoComa();                                       // estructural

            return NodoAST.Binario(operador.Lexema, NodoAST.Hoja(id), expresion, id.Fila, id.Columna);
        }

        // condicional -> si condicion entonces instrucciones opcionalContrario finsi
        //
        // CONDICIONAL
        // ├── condición
        // ├── INSTRUCCIONES
        // └── CONTRARIO        (solo si aparece)
        private NodoAST? Condicional()
        {
            Token si = Coincidir(TokenTypes.Si);                       // estructural
            NodoAST? condicion = null;

            // Un error en el encabezado se contiene en su propia línea: el
            // cuerpo y el FINSI se siguen analizando normalmente.
            try
            {
                condicion = Condicion();
                Coincidir(TokenTypes.Entonces);                        // estructural
            }
            catch (ErrorSintacticoException e)
            {
                Sincronizar(e.FilaError, TokenTypes.Entonces);
            }

            _bloques.Add(new Bloque(TokenTypes.FinSi, aceptaContrario: true));
            try
            {
                NodoAST instrucciones = Instrucciones();
                NodoAST? contrario = OpcionalContrario();
                ConsumirCierre(TokenTypes.FinSi);                      // estructural

                if (condicion == null)
                    return null;                                       // sin condición no hay CONDICIONAL válido

                var nodo = NodoAST.Construccion(TiposNodo.Condicional, si.Fila, si.Columna, condicion, instrucciones);
                nodo.Agregar(contrario);
                return nodo;
            }
            finally
            {
                _bloques.RemoveAt(_bloques.Count - 1);
            }
        }

        // opcionalContrario -> contrario instrucciones | ε
        //
        // CONTRARIO
        // └── INSTRUCCIONES
        //
        // ε => devuelve null (no se crea un nodo vacío).
        private NodoAST? OpcionalContrario()
        {
            if (!Es(TokenTypes.Contrario))
                return null;

            Token contrario = Avanzar();
            BloqueActual.AceptaContrario = false;                      // un segundo CONTRARIO ya no es válido aquí

            NodoAST instrucciones = Instrucciones();
            return NodoAST.Construccion(TiposNodo.Contrario, contrario.Fila, contrario.Columna, instrucciones);
        }

        // cicloMientras -> mientras condicion instrucciones finmientras
        //
        // MIENTRAS
        // ├── condición
        // └── INSTRUCCIONES
        private NodoAST? CicloMientras()
        {
            Token mientras = Coincidir(TokenTypes.Mientras);
            NodoAST? condicion = null;

            try
            {
                condicion = Condicion();
            }
            catch (ErrorSintacticoException e)
            {
                Sincronizar(e.FilaError);
            }

            _bloques.Add(new Bloque(TokenTypes.FinMientras));
            try
            {
                NodoAST instrucciones = Instrucciones();
                ConsumirCierre(TokenTypes.FinMientras);                // estructural

                if (condicion == null)
                    return null;

                return NodoAST.Construccion(TiposNodo.Mientras, mientras.Fila, mientras.Columna, condicion, instrucciones);
            }
            finally
            {
                _bloques.RemoveAt(_bloques.Count - 1);
            }
        }

        // entrada -> leer ( id ) ;
        //
        // LEER
        // └── IDENTIFICADOR
        private NodoAST Entrada()
        {
            Token leer = Coincidir(TokenTypes.Leer);
            Coincidir(TokenTypes.ParentesisIzq);                       // estructural
            Token id = Coincidir(TokenTypes.Identificador);
            Coincidir(TokenTypes.ParentesisDer);                       // estructural
            ConsumirPuntoComa();                                       // estructural

            return NodoAST.Construccion(TiposNodo.Leer, leer.Fila, leer.Columna, NodoAST.Hoja(id));
        }

        // salida -> escribir ( listaSalida ) ;
        //
        // ESCRIBIR
        // ├── elemento
        // └── ...
        private NodoAST Salida()
        {
            Token escribir = Coincidir(TokenTypes.Escribir);
            Coincidir(TokenTypes.ParentesisIzq);                       // estructural

            var nodo = NodoAST.Construccion(TiposNodo.Escribir, escribir.Fila, escribir.Columna);
            foreach (var elemento in ListaSalida())
                nodo.Agregar(elemento);

            Coincidir(TokenTypes.ParentesisDer);                       // estructural
            ConsumirPuntoComa();                                       // estructural

            return nodo;
        }

        // listaSalida -> elemSalida restoSalida
        private List<NodoAST> ListaSalida()
        {
            var elementos = new List<NodoAST> { ElemSalida() };
            RestoSalida(elementos);
            return elementos;
        }

        // restoSalida -> , elemSalida restoSalida | ε
        private void RestoSalida(List<NodoAST> elementos)
        {
            while (Es(TokenTypes.Coma))
            {
                Avanzar();                                             // estructural
                elementos.Add(ElemSalida());
            }
        }

        // elemSalida -> cadena | expresion
        // No genera nodo propio: devuelve la hoja CADENA o la expresión.
        private NodoAST ElemSalida()
        {
            switch (Actual.Tipo_Token)
            {
                case TokenTypes.Cadena:
                    return NodoAST.Hoja(Avanzar());

                case TokenTypes.ParentesisIzq:
                case TokenTypes.Identificador:
                case TokenTypes.Entero:
                case TokenTypes.Real:
                    return Expresion();

                default:
                    throw Fallar(TiposErrorSintactico.TokenInesperado,
                                 string.Join(" | ", TokenTypes.Cadena, TokenTypes.ParentesisIzq,
                                             TokenTypes.Identificador, TokenTypes.Entero, TokenTypes.Real),
                                 Actual.Fila);
            }
        }

        // ============================================================
        // CONDICIONES Y EXPRESIONES
        // ============================================================

        // condicion -> expresion opRel expresion
        //
        // <op-relacional>
        // ├── expresión izquierda
        // └── expresión derecha
        private NodoAST Condicion()
        {
            Token inicio = Actual;
            NodoAST izquierda = Expresion();
            Token operador = OpRel();
            NodoAST derecha = Expresion();

            return NodoAST.Binario(operador.Lexema, izquierda, derecha, inicio.Fila, inicio.Columna);
        }

        // opRel -> < | <= | > | >= | = | <>
        // Devuelve el token del operador para que Condicion() arme el nodo binario.
        private Token OpRel()
        {
            switch (Actual.Tipo_Token)
            {
                case TokenTypes.MenorQue:
                case TokenTypes.MenorIgual:
                case TokenTypes.MayorQue:
                case TokenTypes.MayorIgual:
                case TokenTypes.Igual:
                case TokenTypes.Diferente:
                    return Avanzar();

                default:
                    throw Fallar(TiposErrorSintactico.FaltaSimbolo,
                                 string.Join(" | ", TokenTypes.MenorQue, TokenTypes.MenorIgual,
                                             TokenTypes.MayorQue, TokenTypes.MayorIgual,
                                             TokenTypes.Igual, TokenTypes.Diferente),
                                 FilaFalta);
            }
        }

        // expresion -> termino expresion'      (expresion' = { (+|-) termino })
        // Asociatividad izquierda: a + b - c  =>  -( +(a,b), c )
        private NodoAST Expresion()
        {
            Token inicio = Actual;
            NodoAST izquierdo = Termino();

            while (Es(TokenTypes.Suma) || Es(TokenTypes.Menos))
            {
                Token operador = Avanzar();
                NodoAST derecho = Termino();
                izquierdo = NodoAST.Binario(operador.Lexema, izquierdo, derecho, inicio.Fila, inicio.Columna);
            }

            return izquierdo;
        }

        // termino -> factor termino'           (termino' = { (*|/) factor })
        // Asociatividad izquierda: a * b / c  =>  /( *(a,b), c )
        private NodoAST Termino()
        {
            Token inicio = Actual;
            NodoAST izquierdo = Factor();

            while (Es(TokenTypes.Multiplicacion) || Es(TokenTypes.Division))
            {
                Token operador = Avanzar();
                NodoAST derecho = Factor();
                izquierdo = NodoAST.Binario(operador.Lexema, izquierdo, derecho, inicio.Fila, inicio.Columna);
            }

            return izquierdo;
        }

        // factor -> ( expresion ) | id | entero | real
        // Los paréntesis no generan nodo: se devuelve directamente la expresión.
        private NodoAST Factor()
        {
            switch (Actual.Tipo_Token)
            {
                case TokenTypes.ParentesisIzq:
                {
                    Avanzar();                                         // estructural
                    NodoAST expresion = Expresion();
                    Coincidir(TokenTypes.ParentesisDer);               // estructural
                    return expresion;
                }

                case TokenTypes.Identificador:
                case TokenTypes.Entero:
                case TokenTypes.Real:
                    return NodoAST.Hoja(Avanzar());

                default:
                    throw Fallar(TiposErrorSintactico.TokenInesperado,
                                 string.Join(" | ", TokenTypes.ParentesisIzq, TokenTypes.Identificador,
                                             TokenTypes.Entero, TokenTypes.Real),
                                 Actual.Fila);
            }
        }
    }
}
