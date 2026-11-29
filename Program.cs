using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace LexerProject
{
    /// <summary>
    /// Ejecuta las fases disponibles del compilador en orden:
    /// lexico -> sintactico -> semantico -> codigo intermedio -> codigo objeto.
    /// Cada fase solo inicia cuando la anterior termino sin errores.
    /// </summary>
    class Program
    {
        static void Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;

            // 1) Recibir y leer el archivo fuente.
            string rutaArchivo = args.Length > 0 ? args[0] : PedirRuta();

            if (string.IsNullOrWhiteSpace(rutaArchivo))
            {
                Console.WriteLine("No se proporciono ninguna ruta. Fin del programa.");
                return;
            }

            if (!File.Exists(rutaArchivo))
            {
                Console.WriteLine($"Error: no se encontro el archivo \"{rutaArchivo}\".");
                return;
            }

            string codigoFuente;
            try
            {
                codigoFuente = File.ReadAllText(rutaArchivo);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error al leer el archivo: {ex.Message}");
                return;
            }

            // =========================================================
            // FASE 1: ANALISIS LEXICO
            // =========================================================
            Console.WriteLine();
            Console.WriteLine("=== ANALISIS LEXICO ===");
            Console.WriteLine();

            var lexer = new Lexer(codigoFuente);

            // Tokenize() devuelve tanto los tokens como los errores lexicos.
            // ObtenerTokens() devuelve solo tokens y no serviria para detener
            // el compilador cuando se detectan errores lexicos.
            var (tokens, erroresLexicos) = lexer.Tokenize();

            if (erroresLexicos.Count > 0)
            {
                Console.WriteLine();
                Console.WriteLine($"Analisis lexico terminado con {erroresLexicos.Count} error(es).");
                ImprimirTablaTokens(tokens);
                Console.WriteLine("Compilacion detenida: no se ejecutaran las fases sintactica, semantica ni de codigo intermedio.");
                return;
            }

            Console.WriteLine("Analisis lexico exitoso: sin errores.");

            // =========================================================
            // FASE 2: ANALISIS SINTACTICO
            // =========================================================
            Console.WriteLine();
            Console.WriteLine("=== ANALISIS SINTACTICO ===");
            Console.WriteLine();

            var parser = new Parser(tokens);
            NodoAST arbol = parser.Analizar();

            if (parser.HayErrores)
            {
                Console.WriteLine($"Analisis sintactico terminado con {parser.Errores.Count} error(es).");
                Console.WriteLine("El AST es parcial; no se utilizara para las fases siguientes.");
                ImprimirArbol(arbol);
                ImprimirTablaTokens(tokens);
                Console.WriteLine("Compilacion detenida: no se ejecutaran las fases semantica ni de codigo intermedio.");
                return;
            }

            Console.WriteLine("Analisis sintactico exitoso: sin errores.");

            // =========================================================
            // FASE 3: ANALISIS SEMANTICO
            // =========================================================
            Console.WriteLine();
            Console.WriteLine("=== ANALISIS SEMANTICO ===");
            Console.WriteLine();

            var semantico = new AnalizadorSemantico();
            semantico.Analizar(arbol, tokens);

            if (semantico.HayErrores)
            {
                Console.WriteLine($"Analisis semantico terminado con {semantico.Errores.Count} error(es).");
                ImprimirArbol(arbol);
                ImprimirTablaTokens(tokens);
                Console.WriteLine("Compilacion detenida: no se ejecutara la generacion de codigo intermedio.");
                return;
            }

            Console.WriteLine("Analisis semantico exitoso: sin errores.");

            // Conservar las salidas de las fases anteriores.
            ImprimirArbol(arbol);
            ImprimirTablaTokens(tokens);

            // =========================================================
            // FASE 4: GENERACION DE CODIGO INTERMEDIO
            // =========================================================
            Console.WriteLine();
            Console.WriteLine("=== GENERACION DE CODIGO INTERMEDIO ===");
            Console.WriteLine();

            var generador = new GeneradorIntermedio();
            generador.Generar(arbol);

            ImprimirTablaCuadruplos(generador.ListaCuadruplos);
            ImprimirTablaTemporales(generador.ListaTemporales);

            // =========================================================
            // FASE 6: GENERACION DE CODIGO OBJETO
            // =========================================================
            Console.WriteLine();
            Console.WriteLine("=== GENERACION DE CODIGO OBJETO ===");
            Console.WriteLine();

            var objeto = new GeneradorObjeto(
                generador.ListaCuadruplos,
                generador.ListaTemporales,
                arbol);

            string ensamblador;
            try
            {
                ensamblador = objeto.Generar();
            }
            catch (InvalidOperationException ex)
            {
                Console.WriteLine($"Error al generar codigo objeto: {ex.Message}");
                return;
            }

            foreach (string aviso in objeto.Advertencias)
                Console.WriteLine($"Advertencia: {aviso}");

            string rutaAsm = Path.ChangeExtension(rutaArchivo, ".asm");
            try
            {
                File.WriteAllText(rutaAsm, ensamblador, new UTF8Encoding(false));
                Console.WriteLine($"Archivo generado: {rutaAsm}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"No se pudo escribir \"{rutaAsm}\": {ex.Message}");
            }

            Console.WriteLine();
            Console.WriteLine(ensamblador);

            ImprimirMapaMemoria(objeto.MapaMemoria);
            ImprimirMetricasObjeto(objeto);
        }

        private static string PedirRuta()
        {
            Console.Write("Ingrese la ruta del archivo .txt a analizar: ");
            return Console.ReadLine() ?? string.Empty;
        }

        private static void ImprimirArbol(NodoAST arbol)
        {
            Console.WriteLine();
            Console.WriteLine("=== AST ===");
            Console.WriteLine();
            arbol.Imprimir();
        }

        private static void ImprimirTablaTokens(List<Token> tokens)
        {
            const string formato = "{0,-18} {1,-20} {2,-6} {3,-8} {4,-10}";
            string separador = new string('-', 66);

            Console.WriteLine();
            Console.WriteLine("=== TABLA DE TOKENS ===");
            Console.WriteLine();
            Console.WriteLine(string.Format(formato, "Tipo_Token", "Lexema", "Fila", "Columna", "Tipo_Dato"));
            Console.WriteLine(separador);

            foreach (Token token in tokens)
            {
                Console.WriteLine(string.Format(
                    formato,
                    token.Tipo_Token,
                    EscaparLexema(token.Lexema),
                    token.Fila,
                    token.Columna,
                    NombreTipoDato(token.Tipo_Dato)));
            }

            Console.WriteLine(separador);
            Console.WriteLine($"Total de tokens: {tokens.Count}");
        }

        private static void ImprimirTablaCuadruplos(List<Cuadruplo> cuadruplos)
        {
            const string formato = "{0,-5} {1,-13} {2,-24} {3,-20} {4,-24}";
            string separador = new string('-', 90);

            Console.WriteLine();
            Console.WriteLine("=== TABLA DE CUADRUPLOS ===");
            Console.WriteLine();
            Console.WriteLine(string.Format(formato, "#", "Operador", "Arg1", "Arg2", "Resultado"));
            Console.WriteLine(separador);

            foreach (Cuadruplo c in cuadruplos)
            {
                Console.WriteLine(string.Format(
                    formato,
                    c.Numero,
                    c.Operador,
                    EscaparLexema(c.Arg1),
                    EscaparLexema(c.Arg2),
                    EscaparLexema(c.Resultado)));
            }

            Console.WriteLine(separador);
            Console.WriteLine($"Total de cuadruplos: {cuadruplos.Count}");
        }

        private static void ImprimirTablaTemporales(List<Temporal> temporales)
        {
            const string formato = "{0,-15} {1,-15} {2,-29}";
            string separador = new string('-', 61);

            Console.WriteLine();
            Console.WriteLine("=== TABLA DE TEMPORALES ===");
            Console.WriteLine();
            Console.WriteLine(string.Format(formato,
                "Temporal", "Tipo", "Creado en el cuadruplo #"));
            Console.WriteLine(separador);

            foreach (Temporal temporal in temporales)
            {
                Console.WriteLine(string.Format(
                    formato,
                    temporal.Nombre,
                    temporal.Tipo.ToString().ToLowerInvariant(),
                    temporal.CuadruploCreacion));
            }

            Console.WriteLine(separador);
            Console.WriteLine($"Total de temporales: {temporales.Count}");
        }

        private static void ImprimirMapaMemoria(List<EntradaMemoria> mapa)
        {
            const string formato = "{0,-16} {1,-14} {2,-10} {3,-10}";
            string separador = new string('-', 52);

            Console.WriteLine();
            Console.WriteLine("=== MAPA DE MEMORIA (segmento de datos) ===");
            Console.WriteLine();
            Console.WriteLine(string.Format(formato, "Nombre", "Desplazamiento", "Tipo", "Clase"));
            Console.WriteLine(separador);

            foreach (EntradaMemoria e in mapa)
            {
                Console.WriteLine(string.Format(
                    formato, e.Nombre, e.Desplazamiento.ToString("X4") + "h", e.Tipo, e.Clase));
            }

            Console.WriteLine(separador);
        }

        private static void ImprimirMetricasObjeto(GeneradorObjeto objeto)
        {
            Console.WriteLine();
            Console.WriteLine("=== METRICAS DEL CODIGO OBJETO ===");
            Console.WriteLine();
            Console.WriteLine($"Instrucciones generadas (sin biblioteca): {objeto.InstruccionesGeneradas}");
            Console.WriteLine($"Instrucciones que acceden a memoria:      {objeto.InstruccionesConMemoria}");
            Console.WriteLine($"Temporales en memoria:                    {objeto.TemporalesEnMemoria}");
        }

        // Nombre del tipo anotado por el analizador semantico.
        private static string NombreTipoDato(TipoDato? tipo)
            => tipo.HasValue ? tipo.Value.ToString().ToLowerInvariant() : "-";

        // Evita que saltos de linea y tabulaciones rompan la tabla.
        private static string EscaparLexema(string lexema)
        {
            if (string.IsNullOrEmpty(lexema))
                return "<EOF>";

            return lexema
                .Replace("\r\n", "\\n")
                .Replace("\n", "\\n")
                .Replace("\r", "\\n")
                .Replace("\t", "\\t");
        }
    }
}
