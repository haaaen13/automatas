
#nullable enable
using System;
using System.Collections.Generic;

namespace LexerProject
{
    /// <summary>
    /// Genera y almacena cuadruplos, temporales y etiquetas.
    /// Recorre el AST y delega las instrucciones a sus
    /// generadores especializados.
    /// </summary>
    public class GeneradorIntermedio
    {
        // Contadores independientes para temporales (t1, t2, ...)
        // y etiquetas (L1, L2, ...).
        private int contadorTemporales = 0;
        private int contadorEtiquetas = 0;

        // Resultados que podran consultar Program.cs
        // y las fases posteriores.
        public List<Cuadruplo> ListaCuadruplos { get; }
            = new List<Cuadruplo>();

        public List<Temporal> ListaTemporales { get; }
            = new List<Temporal>();

        // Textos literales utilizados por ESCRIBIR, sin duplicados.
        // Se conservan con el lexema original para la futura
        // fase de codigo objeto.
        public HashSet<string> CadenasLiterales { get; }
            = new HashSet<string>(StringComparer.Ordinal);


        // ============================================================
        // FUNCIONES AUXILIARES
        // ============================================================

        /// <summary>
        /// Crea un cuadruplo con numero consecutivo
        /// y lo agrega a la lista.
        /// El simbolo "_" se usa en los campos que no se necesitan.
        /// </summary>
        private void Emitir(
            string operador,
            string arg1,
            string arg2,
            string resultado)
        {
            ListaCuadruplos.Add(new Cuadruplo
            {
                Numero = ListaCuadruplos.Count + 1,
                Operador = operador,
                Arg1 = arg1,
                Arg2 = arg2,
                Resultado = resultado
            });
        }

        /// <summary>
        /// Crea y registra un temporal unico del tipo indicado.
        /// Debe llamarse justo antes de emitir el cuadruplo que
        /// define el temporal, para registrar correctamente
        /// CuadruploCreacion.
        /// </summary>
        private string NuevoTemporal(TipoDato tipo)
        {
            string nombre = $"t{++contadorTemporales}";

            ListaTemporales.Add(new Temporal
            {
                Nombre = nombre,
                Tipo = tipo,
                CuadruploCreacion = ListaCuadruplos.Count + 1
            });

            return nombre;
        }

        /// <summary>
        /// Reserva y devuelve el nombre de una etiqueta unica.
        /// No emite por si misma la instruccion label.
        /// </summary>
        private string NuevaEtiqueta()
        {
            return $"L{++contadorEtiquetas}";
        }

        /// <summary>
        /// Devuelve el mismo lugar si ya es real.
        /// Si es entero, emite int2real en un temporal nuevo
        /// y devuelve ese nuevo lugar.
        /// </summary>
        private Lugar ConvertirAReal(Lugar origen)
        {
            if (origen == null)
                throw new ArgumentNullException(nameof(origen));

            if (origen.Tipo == TipoDato.Real)
                return origen;

            if (origen.Tipo != TipoDato.Entero)
                throw new InvalidOperationException(
                    $"No se puede convertir {origen.Tipo} a Real.");

            string temporal = NuevoTemporal(TipoDato.Real);

            Emitir("int2real", origen.Nombre, "_", temporal);

            return new Lugar(temporal, TipoDato.Real);
        }


        // ============================================================
        // FUNCIONES PRINCIPALES
        // ============================================================

        // ------------------------------------------------------------
        // 1. GENERAR
        // ------------------------------------------------------------

        /// <summary>
        /// Recorre las instrucciones del AST en el orden original.
        /// Las expresiones internas se procesaran en los
        /// metodos especializados.
        /// Los nodos de declaraciones no producen codigo intermedio.
        /// </summary>
        public void Generar(NodoAST nodo)
        {
            if (nodo == null)
                throw new ArgumentNullException(nameof(nodo));

            // En este AST la asignacion es una operacion binaria
            // cuyo Tipo es el lexema "<-",
            // no una construccion ASIGNACION.
            if (nodo.Categoria == CategoriaNodo.Operacion)
            {
                if (nodo.Tipo == Operadores.Asignacion)
                {
                    GenerarAsignacion(nodo);
                    return;
                }

                throw new InvalidOperationException(
                    $"Operacion inesperada como instruccion: {nodo.Tipo} " +
                    $"(fila {nodo.Fila}, columna {nodo.Columna}).");
            }

            if (nodo.Categoria != CategoriaNodo.Construccion)
                throw new InvalidOperationException(
                    $"Nodo inesperado como instruccion: {nodo.Tipo} " +
                    $"(fila {nodo.Fila}, columna {nodo.Columna}).");

            switch (nodo.Tipo)
            {
                case TiposNodo.Programa:

                    // PROGRAMA contiene: nombre,
                    // DECLARACIONES e INSTRUCCIONES.
                    // Solo las INSTRUCCIONES generan cuadruplos.
                    foreach (NodoAST hijo in nodo.Hijos)
                    {
                        if (hijo.Tipo == TiposNodo.Instrucciones)
                            Generar(hijo);
                    }
                    break;

                case TiposNodo.Instrucciones:
                case TiposNodo.Contrario:

                    // Recorrido secuencial.
                    // Permite instrucciones anidadas.
                    // CONTRARIO envuelve un nodo INSTRUCCIONES.
                    foreach (NodoAST hijo in nodo.Hijos)
                        Generar(hijo);

                    break;

                case TiposNodo.Declaraciones:
                case TiposNodo.Declaracion:

                    // Las declaraciones no generan codigo intermedio.
                    break;

                case TiposNodo.Condicional:
                    GenerarCondicional(nodo);
                    break;

                case TiposNodo.Mientras:
                    GenerarMientras(nodo);
                    break;

                case TiposNodo.Leer:
                    GenerarEntrada(nodo);
                    break;

                case TiposNodo.Escribir:
                    GenerarSalida(nodo);
                    break;

                default:
                    throw new InvalidOperationException(
                        $"Construccion no soportada: {nodo.Tipo} " +
                        $"(fila {nodo.Fila}, columna {nodo.Columna}).");
            }
        }


        // ------------------------------------------------------------
        // 2. GENERAR EXPRESION
        // ------------------------------------------------------------

        /// <summary>
        /// Genera cuadruplos para una expresion recorriendo
        /// el AST en postorden.
        ///
        /// Las hojas ENTERO, REAL e IDENTIFICADOR
        /// no generan instrucciones:
        /// devuelven un Lugar con su lexema y tipo.
        ///
        /// Las operaciones aritmeticas y relacionales generan
        /// sus operandos, promocionan enteros a reales cuando
        /// corresponde y emiten un cuadruplo cuyo resultado
        /// se guarda en un temporal nuevo.
        /// </summary>
        private Lugar GenerarExpresion(NodoAST nodo)
        {
            if (nodo == null)
                throw new ArgumentNullException(nameof(nodo));

            // El analizador semantico debe haber
            // asignado un tipo valido a toda expresion.
            if (!nodo.TipoDato.HasValue ||
                nodo.TipoDato.Value == TipoDato.Error)
                throw new InvalidOperationException(
                    $"Expresion sin tipo valido: {nodo.Tipo} " +
                    $"(fila {nodo.Fila}, columna {nodo.Columna}).");

            // CASO 1: EL NODO ES UNA HOJA
            if (nodo.Categoria == CategoriaNodo.Hoja)
            {
                switch (nodo.Tipo)
                {
                    case TokenTypes.Entero:
                    case TokenTypes.Real:
                    case TokenTypes.Identificador:

                        // No se crea cuadruplo para
                        // una constante o variable.
                        return new Lugar(
                            nodo.Valor!,
                            nodo.TipoDato.Value);

                    default:
                        throw new InvalidOperationException(
                            $"Hoja no permitida en expresion: {nodo.Tipo} " +
                            $"(fila {nodo.Fila}, columna {nodo.Columna}).");
                }
            }

            // CASO 2: EL NODO ES UNA OPERACION
            if (nodo.Categoria == CategoriaNodo.Operacion)
            {
                ClaseOperador clase =
                    Operadores.Clasificar(nodo.Tipo);

                if (clase != ClaseOperador.Aritmetico &&
                    clase != ClaseOperador.Relacional)
                    throw new InvalidOperationException(
                        $"Operador no permitido en expresion: {nodo.Tipo} " +
                        $"(fila {nodo.Fila}, columna {nodo.Columna}).");

                // POSTORDEN:
                // Primero procesar los hijos.
                Lugar izquierdo =
                    GenerarExpresion(nodo.Izquierdo);

                Lugar derecho =
                    GenerarExpresion(nodo.Derecho);

                // PROMOCION DE TIPOS:
                // Si un operando es entero y otro real,
                // convertir el entero a real.
                if (izquierdo.Tipo == TipoDato.Entero &&
                    derecho.Tipo == TipoDato.Real)
                {
                    izquierdo = ConvertirAReal(izquierdo);
                }
                else if (izquierdo.Tipo == TipoDato.Real &&
                         derecho.Tipo == TipoDato.Entero)
                {
                    derecho = ConvertirAReal(derecho);
                }

                // Obtener el tipo calculado
                // previamente por el analizador semantico.
                TipoDato tipoResultado = nodo.TipoDato.Value;

                // Las operaciones relacionales
                // deben producir resultados Logico.
                if (clase == ClaseOperador.Relacional &&
                    tipoResultado != TipoDato.Logico)
                    throw new InvalidOperationException(
                        $"Comparacion sin resultado Logico: {nodo.Tipo}.");

                // Las operaciones aritmeticas
                // solamente pueden producir Entero o Real.
                if (clase == ClaseOperador.Aritmetico &&
                    tipoResultado != TipoDato.Entero &&
                    tipoResultado != TipoDato.Real)
                    throw new InvalidOperationException(
                        $"Operacion aritmetica con tipo invalido: {nodo.Tipo}.");

                // Entero / Entero conserva
                // el tipo Entero establecido por el semantico.
                //
                // Crear temporal e inmediatamente
                // emitir el cuadruplo que lo define.
                string temporal = NuevoTemporal(tipoResultado);

                Emitir(
                    nodo.Tipo,
                    izquierdo.Nombre,
                    derecho.Nombre,
                    temporal);

                return new Lugar(temporal, tipoResultado);
            }

            throw new InvalidOperationException(
                $"Nodo no permitido como expresion: {nodo.Tipo} " +
                $"(fila {nodo.Fila}, columna {nodo.Columna}).");
        }


        // ------------------------------------------------------------
        // 3. GENERAR ASIGNACION
        // ------------------------------------------------------------

        /// <summary>
        /// Genera el cuadruplo de una asignacion
        /// representada por el operador "<-".
        ///
        /// El hijo izquierdo es el identificador destino
        /// y el derecho es la expresion.
        ///
        /// Solo se promociona Entero a Real
        /// cuando el destino es Real.
        /// </summary>
        private void GenerarAsignacion(NodoAST nodo)
        {
            if (nodo == null)
                throw new ArgumentNullException(nameof(nodo));

            if (nodo.Categoria != CategoriaNodo.Operacion ||
                nodo.Tipo != Operadores.Asignacion)
                throw new InvalidOperationException(
                    $"Se esperaba una asignacion '<-' " +
                    $"y se recibio '{nodo.Tipo}'.");

            NodoAST destino = nodo.Izquierdo;
            NodoAST expresion = nodo.Derecho;

            if (destino.Tipo != TokenTypes.Identificador ||
                string.IsNullOrEmpty(destino.Valor) ||
                !destino.TipoDato.HasValue ||
                destino.TipoDato.Value == TipoDato.Error)
                throw new InvalidOperationException(
                    $"Destino invalido en asignacion " +
                    $"(fila {nodo.Fila}, columna {nodo.Columna}).");

            // Generar primero las operaciones
            // del lado derecho (postorden).
            Lugar valor = GenerarExpresion(expresion);

            // Si el destino es Real y el resultado
            // es Entero, realizar la conversion.
            if (destino.TipoDato.Value == TipoDato.Real &&
                valor.Tipo == TipoDato.Entero)
            {
                valor = ConvertirAReal(valor);
            }
            else if (destino.TipoDato.Value != valor.Tipo)
            {
                // El analizador semantico
                // deberia impedir este caso.
                throw new InvalidOperationException(
                    $"Tipos incompatibles en asignacion: " +
                    $"{destino.TipoDato.Value} <- {valor.Tipo}.");
            }

            // Se utiliza '<-' tambien
            // en el codigo intermedio de este proyecto.
            Emitir(
                Operadores.Asignacion,
                valor.Nombre,
                "_",
                destino.Valor!);
        }


        // ------------------------------------------------------------
        // 4. GENERAR CONDICIONAL
        // ------------------------------------------------------------

        /// <summary>
        /// Traduce un nodo CONDICIONAL del AST.
        ///
        /// Hijos[0] = condicion relacional (Logico).
        /// Hijos[1] = INSTRUCCIONES de la rama verdadera.
        /// Hijos[2] = CONTRARIO (opcional).
        ///
        /// Usa if_false para saltar a la rama falsa
        /// o al final del SI.
        /// </summary>
        private void GenerarCondicional(NodoAST nodo)
        {
            if (nodo == null)
                throw new ArgumentNullException(nameof(nodo));

            if (nodo.Categoria != CategoriaNodo.Construccion ||
                nodo.Tipo != TiposNodo.Condicional ||
                (nodo.Hijos.Count != 2 &&
                 nodo.Hijos.Count != 3))
                throw new InvalidOperationException(
                    "Se esperaba un nodo CONDICIONAL con 2 o 3 hijos.");

            if (nodo.Hijos[1].Tipo != TiposNodo.Instrucciones)
                throw new InvalidOperationException(
                    "El segundo hijo del CONDICIONAL debe ser INSTRUCCIONES.");

            bool tieneContrario = nodo.Hijos.Count == 3;

            if (tieneContrario &&
                nodo.Hijos[2].Tipo != TiposNodo.Contrario)
                throw new InvalidOperationException(
                    "El tercer hijo del CONDICIONAL debe ser CONTRARIO.");

            // Generar la condicion.
            Lugar condicion =
                GenerarExpresion(nodo.Hijos[0]);

            if (condicion.Tipo != TipoDato.Logico)
                throw new InvalidOperationException(
                    "La condicion del SI debe producir un resultado Logico.");

            // Si no existe CONTRARIO,
            // la etiqueta falsa tambien sera la final.
            string etiquetaFalsa = NuevaEtiqueta();

            string etiquetaFin = tieneContrario
                ? NuevaEtiqueta()
                : etiquetaFalsa;

            // Si la condicion es falsa,
            // saltar a la rama falsa o al final.
            Emitir(
                "if_false",
                condicion.Nombre,
                "_",
                etiquetaFalsa);

            // Procesar instrucciones verdaderas.
            Generar(nodo.Hijos[1]);

            if (tieneContrario)
            {
                // Evitar ejecutar CONTRARIO
                // despues de la rama verdadera.
                Emitir("goto", "_", "_", etiquetaFin);

                // Comienzo de la rama falsa.
                Emitir("label", etiquetaFalsa, "_", "_");

                // Procesar las instrucciones de CONTRARIO.
                Generar(nodo.Hijos[2]);
            }

            // Punto donde termina el condicional.
            Emitir("label", etiquetaFin, "_", "_");
        }


        // ------------------------------------------------------------
        // 5. GENERAR MIENTRAS
        // ------------------------------------------------------------

        /// <summary>
        /// Traduce un ciclo MIENTRAS del AST.
        ///
        /// Hijos[0] = condicion relacional (Logico).
        /// Hijos[1] = INSTRUCCIONES del ciclo.
        ///
        /// La etiqueta de inicio se emite
        /// antes de evaluar la condicion,
        /// para que se recalcule en cada iteracion.
        /// </summary>
        private void GenerarMientras(NodoAST nodo)
        {
            if (nodo == null)
                throw new ArgumentNullException(nameof(nodo));

            if (nodo.Categoria != CategoriaNodo.Construccion ||
                nodo.Tipo != TiposNodo.Mientras ||
                nodo.Hijos.Count != 2)
                throw new InvalidOperationException(
                    "Se esperaba un nodo MIENTRAS con 2 hijos.");

            if (nodo.Hijos[1].Tipo != TiposNodo.Instrucciones)
                throw new InvalidOperationException(
                    "El segundo hijo de MIENTRAS debe ser INSTRUCCIONES.");

            // Crear etiqueta de inicio.
            string etiquetaInicio = NuevaEtiqueta();

            // Marcar comienzo del ciclo.
            Emitir("label", etiquetaInicio, "_", "_");

            // Generar la condicion despues de la etiqueta.
            Lugar condicion =
                GenerarExpresion(nodo.Hijos[0]);

            if (condicion.Tipo != TipoDato.Logico)
                throw new InvalidOperationException(
                    "La condicion de MIENTRAS debe producir un resultado Logico.");

            // Crear etiqueta de salida.
            string etiquetaSalida = NuevaEtiqueta();

            // Si la condicion es falsa,
            // saltar fuera del ciclo.
            Emitir(
                "if_false",
                condicion.Nombre,
                "_",
                etiquetaSalida);

            // Generar las instrucciones del cuerpo.
            Generar(nodo.Hijos[1]);

            // Regresar al comienzo del ciclo.
            Emitir("goto", "_", "_", etiquetaInicio);

            // Marcar la salida.
            Emitir("label", etiquetaSalida, "_", "_");
        }


        // ------------------------------------------------------------
        // 6. GENERAR ENTRADA
        // ------------------------------------------------------------

        /// <summary>
        /// Traduce LEER:
        /// su unico hijo es el IDENTIFICADOR
        /// que recibira el dato.
        ///
        /// Emite (read, _, _, variable).
        /// </summary>
        private void GenerarEntrada(NodoAST nodo)
        {
            if (nodo == null)
                throw new ArgumentNullException(nameof(nodo));

            if (nodo.Categoria != CategoriaNodo.Construccion ||
                nodo.Tipo != TiposNodo.Leer ||
                nodo.Hijos.Count != 1)
                throw new InvalidOperationException(
                    "Se esperaba un nodo LEER con un unico hijo IDENTIFICADOR.");

            NodoAST identificador = nodo.Hijos[0];

            if (identificador.Categoria != CategoriaNodo.Hoja ||
                identificador.Tipo != TokenTypes.Identificador ||
                string.IsNullOrEmpty(identificador.Valor))
                throw new InvalidOperationException(
                    $"Identificador invalido en LEER " +
                    $"(fila {nodo.Fila}, columna {nodo.Columna}).");

            // Generar lectura.
            Emitir("read", "_", "_", identificador.Valor);
        }


        // ------------------------------------------------------------
        // 7. GENERAR SALIDA
        // ------------------------------------------------------------

        /// <summary>
        /// Traduce ESCRIBIR:
        /// cada hijo representa un elemento de salida.
        ///
        /// Para CADENA emite print del lexema
        /// y lo registra una sola vez.
        ///
        /// Para IDENTIFICADOR, literales numericos
        /// o expresiones, utiliza GenerarExpresion()
        /// y emite un print con el resultado.
        /// </summary>
        private void GenerarSalida(NodoAST nodo)
        {
            if (nodo == null)
                throw new ArgumentNullException(nameof(nodo));

            if (nodo.Categoria != CategoriaNodo.Construccion ||
                nodo.Tipo != TiposNodo.Escribir ||
                nodo.Hijos.Count == 0)
                throw new InvalidOperationException(
                    "Se esperaba un nodo ESCRIBIR con uno o mas elementos.");

            // Recorrer cada elemento de la instruccion.
            foreach (NodoAST elemento in nodo.Hijos)
            {
                // CASO 1: CADENA LITERAL
                if (elemento.Categoria == CategoriaNodo.Hoja &&
                    elemento.Tipo == TokenTypes.Cadena)
                {
                    if (elemento.Valor == null)
                        throw new InvalidOperationException(
                            "Cadena sin lexema en ESCRIBIR.");

                    // Guardar cadena sin duplicados.
                    CadenasLiterales.Add(elemento.Valor);

                    // Generar impresion de la cadena.
                    Emitir("print", elemento.Valor, "_", "_");
                }
                else
                {
                    // CASO 2:
                    // IDENTIFICADOR, ENTERO, REAL
                    // o una expresion aritmetica.
                    Lugar lugar =
                        GenerarExpresion(elemento);

                    Emitir("print", lugar.Nombre, "_", "_");
                }
            }
        }
    }
}
