#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LexerProject
{
    /// <summary>
    /// Elemento del mapa de memoria del segmento de datos.
    /// </summary>
    public class EntradaMemoria
    {
        public string Nombre { get; set; } = string.Empty;
        public int Desplazamiento { get; set; }
        public string Tipo { get; set; } = string.Empty;   // entero | real | logico | cadena
        public string Clase { get; set; } = string.Empty;  // variable | temporal | cadena
    }

    /// <summary>
    /// FASE 6: generacion de codigo objeto.
    /// Traduce la lista de cuadruplos de la Fase 4 a ensamblador 8086
    /// (sintaxis Intel, EMU8086, modelo small).
    ///
    /// Representaciones:
    ///   - entero: 16 bits con signo.
    ///   - real: punto fijo x10 (15.5 se guarda como 155).
    ///   - logico: 0 / 1 en memoria.
    /// Convenciones: v_nombre (variables), tN (temporales), msgN (cadenas),
    /// etiquetas del cuadruplo (L1, L2...), cierto_k / finc_k / sigue_k,
    /// leerK / leidoK (reintento de lectura).
    ///
    /// Lectura validada: READ_INT y READ_REAL devuelven CF=0 si el dato es del tipo
    /// esperado y CF=1 si no. Ante CF=1 el codigo generado muestra un mensaje de error
    /// segun el tipo y vuelve a ejecutar la solicitud del dato (el print inmediatamente
    /// anterior al read) para pedirlo otra vez.
    /// </summary>
    public class GeneradorObjeto
    {
        private readonly List<Cuadruplo> _cuadruplos;
        private readonly Dictionary<string, TipoDato> _tiposTemporales;
        private readonly Dictionary<string, TipoDato> _tiposVariables =
            new Dictionary<string, TipoDato>(StringComparer.Ordinal);
        private readonly List<string> _variables = new List<string>();
        private readonly List<string> _cadenas = new List<string>();   // texto sin comillas

        private readonly List<string> _codigo = new List<string>();     // seccion .code (sin biblioteca)
        private int _k = 0;                                             // contador de comparaciones / saltos / lecturas

        // Mensajes de error de lectura: solo se emiten en .data si algun read los usa.
        private bool _usaErrEntero = false;
        private bool _usaErrReal = false;
        private const string TextoErrEntero = "Dato invalido: se esperaba un entero (-32768 a 32767).";
        private const string TextoErrReal = "Dato invalido: se esperaba un real (-3276.8 a 3276.7).";

        private static readonly Regex RxEntero = new Regex(@"^-?\d+$");
        private static readonly Regex RxReal = new Regex(@"^-?\d+\.\d+$");
        private static readonly Regex RxMemoria = new Regex(@"\b(v_\w+|t\d+)\b");

        public List<EntradaMemoria> MapaMemoria { get; } = new List<EntradaMemoria>();
        public List<string> Advertencias { get; } = new List<string>();

        // Metricas del reporte.
        public int InstruccionesGeneradas { get; private set; }
        public int InstruccionesConMemoria { get; private set; }
        public int TemporalesEnMemoria => _tiposTemporales.Count;

        /// <summary>Texto completo del archivo .asm (tras llamar a Generar).</summary>
        public string Ensamblador { get; private set; } = string.Empty;

        public GeneradorObjeto(
            List<Cuadruplo> cuadruplos,
            List<Temporal> temporales,
            NodoAST arbol)
        {
            _cuadruplos = cuadruplos ?? throw new ArgumentNullException(nameof(cuadruplos));
            if (temporales == null) throw new ArgumentNullException(nameof(temporales));
            if (arbol == null) throw new ArgumentNullException(nameof(arbol));

            _tiposTemporales = temporales.ToDictionary(
                t => t.Nombre, t => t.Tipo, StringComparer.Ordinal);

            LeerDeclaraciones(arbol);
            RecolectarCadenas();
        }

        // ============================================================
        // Entrada: tabla de variables (desde las DECLARACION del AST)
        // ============================================================

        private void LeerDeclaraciones(NodoAST nodo)
        {
            if (nodo.Categoria == CategoriaNodo.Construccion &&
                nodo.Tipo == TiposNodo.Declaracion && nodo.Hijos.Count >= 2)
            {
                NodoAST tipoNodo = nodo.Hijos[nodo.Hijos.Count - 1];
                TipoDato tipo = tipoNodo.Tipo == TokenTypes.TipoReal
                    ? TipoDato.Real : TipoDato.Entero;

                for (int i = 0; i < nodo.Hijos.Count - 1; i++)
                {
                    string id = nodo.Hijos[i].Valor ?? string.Empty;
                    if (id.Length == 0 || _tiposVariables.ContainsKey(id)) continue;
                    _tiposVariables[id] = tipo;
                    _variables.Add(id);
                }
                return;
            }

            foreach (NodoAST hijo in nodo.Hijos)
                LeerDeclaraciones(hijo);
        }

        // La tabla de cadenas se arma recorriendo los cuadruplos print en orden,
        // asi msg1, msg2... salen siempre en orden de aparicion.
        private void RecolectarCadenas()
        {
            foreach (Cuadruplo c in _cuadruplos)
            {
                if (c.Operador == "print" && EsCadena(c.Arg1))
                {
                    string texto = QuitarComillas(c.Arg1);
                    if (!_cadenas.Contains(texto)) _cadenas.Add(texto);
                }
            }
        }

        private static bool EsCadena(string a) => a.Length >= 2 && a[0] == '\'';

        private static string QuitarComillas(string a) =>
            a.Length >= 2 && a[0] == '\'' && a[a.Length - 1] == '\''
                ? a.Substring(1, a.Length - 2) : a;

        // ============================================================
        // Operandos
        // ============================================================

        private static bool EsConstante(string a) => RxEntero.IsMatch(a) || RxReal.IsMatch(a);

        private TipoDato TipoDe(string a)
        {
            if (RxEntero.IsMatch(a)) return TipoDato.Entero;
            if (RxReal.IsMatch(a)) return TipoDato.Real;
            if (_tiposVariables.TryGetValue(a, out TipoDato tv)) return tv;
            if (_tiposTemporales.TryGetValue(a, out TipoDato tt)) return tt;
            throw new InvalidOperationException($"Operando desconocido en codigo objeto: {a}");
        }

        // Texto del operando en ensamblador: constante ya escalada, v_x o tN.
        private string Op(string a)
        {
            if (RxEntero.IsMatch(a))
            {
                long v = long.Parse(a, CultureInfo.InvariantCulture);
                if (v < -32768 || v > 32767)
                    Advertencias.Add($"La constante entera {a} no cabe en 16 bits.");
                return a;
            }
            if (RxReal.IsMatch(a))
                return EscalarReal(a).ToString(CultureInfo.InvariantCulture);
            if (_tiposVariables.ContainsKey(a)) return "v_" + a;
            return a; // temporal
        }

        private long EscalarReal(string lexema)
        {
            decimal d = decimal.Parse(lexema, CultureInfo.InvariantCulture);
            long v = (long)Math.Round(d * 10m, MidpointRounding.AwayFromZero);
            if (Math.Round(d, 1) != d)
                Advertencias.Add($"El real {lexema} tiene mas de un decimal: se guarda como {v / 10m:0.0}.");
            if (v < -32768 || v > 32767)
                Advertencias.Add($"El real {lexema} (x10) no cabe en 16 bits.");
            return v;
        }

        private string Destino(string a) => _tiposVariables.ContainsKey(a) ? "v_" + a : a;

        // ============================================================
        // Emision
        // ============================================================

        private void I(string instruccion)
        {
            _codigo.Add("    " + instruccion);
            InstruccionesGeneradas++;
            if (RxMemoria.IsMatch(instruccion)) InstruccionesConMemoria++;
        }

        private void Etiqueta(string nombre) => _codigo.Add(nombre + ":");

        private void Comentario(Cuadruplo c) =>
            _codigo.Add($"; ({c.Numero}) ({c.Operador}, {c.Arg1}, {c.Arg2}, {c.Resultado})");

        // ============================================================
        // Generacion
        // ============================================================

        public string Generar()
        {
            _codigo.Clear();
            Advertencias.Clear();
            InstruccionesGeneradas = 0;
            InstruccionesConMemoria = 0;
            _k = 0;
            _usaErrEntero = false;
            _usaErrReal = false;

            ValidarNombres();

            // Posicion en _codigo donde empieza el print (de cadena) del cuadruplo anterior;
            // -1 si el cuadruplo anterior no fue un print de cadena. Un read la usa como
            // inicio de la "solicitud del dato" para repetirla cuando el dato es invalido.
            int inicioPrompt = -1;

            foreach (Cuadruplo c in _cuadruplos)
            {
                int inicio = _codigo.Count;
                Comentario(c);
                switch (c.Operador)
                {
                    case "read": GenerarLeer(c, inicioPrompt); break;
                    case "<-": GenerarAsignacion(c); break;
                    case "int2real": GenerarInt2Real(c); break;
                    case "+":
                    case "-": GenerarSumaResta(c); break;
                    case "*": GenerarMultiplicacion(c); break;
                    case "/": GenerarDivision(c); break;
                    case "<":
                    case "<=":
                    case ">":
                    case ">=":
                    case "=":
                    case "<>": GenerarRelacional(c); break;
                    case "if_false": GenerarIfFalse(c); break;
                    case "goto": I("jmp " + c.Resultado); break;
                    case "label": Etiqueta(c.Arg1); break;
                    case "print": GenerarPrint(c); break;
                    default:
                        throw new InvalidOperationException(
                            $"Cuadruplo no soportado en codigo objeto: {c.Operador} (#{c.Numero}).");
                }

                inicioPrompt = (c.Operador == "print" && EsCadena(c.Arg1)) ? inicio : -1;
            }

            ConstruirMapaMemoria();
            Ensamblador = ArmarArchivo();
            return Ensamblador;
        }

        private void ValidarNombres()
        {
            // EMU8086 no distingue mayusculas: v_Total y v_total serian la misma etiqueta.
            var vistos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string v in _variables)
            {
                if (vistos.TryGetValue(v, out string? otro))
                    Advertencias.Add($"Las variables '{otro}' y '{v}' chocan en ensamblador (no distingue mayusculas).");
                else vistos[v] = v;
            }
        }

        // Lectura validada:
        //
        //   leerK:                      <- (se inserta antes del print de la solicitud)
        //       mov dx, offset msgN        ; solicitud del dato (cuadruplo print previo)
        //       call PRINT_STR
        //       call PRINT_NL
        //       call READ_INT / READ_REAL  ; CF=0 valido, CF=1 invalido
        //       jnc leidoK
        //       mov dx, offset err_entero / err_real
        //       call PRINT_STR
        //       call PRINT_NL
        //       jmp leerK                  ; vuelve a imprimir la solicitud y a leer
        //   leidoK:
        //       mov v_x, ax
        //
        // Si el read no tiene un print de cadena justo antes, el reintento vuelve solo a la lectura.
        private void GenerarLeer(Cuadruplo c, int inicioPrompt)
        {
            bool esReal = TipoDe(c.Resultado) == TipoDato.Real;
            int k = ++_k;
            string reintento = $"leer{k}";
            string correcto = $"leido{k}";

            if (inicioPrompt >= 0)
                _codigo.Insert(inicioPrompt, reintento + ":");
            else
                Etiqueta(reintento);

            I(esReal ? "call READ_REAL" : "call READ_INT");
            I($"jnc {correcto}");              // salto corto: salta solo el bloque de error
            string mensajeError = esReal ? "err_real" : "err_entero";
            if (esReal) _usaErrReal = true; else _usaErrEntero = true;
            I($"mov dx, offset {mensajeError}");
            I("call PRINT_STR");
            I("call PRINT_NL");
            I($"jmp {reintento}");             // jmp alcanza cualquier distancia
            Etiqueta(correcto);
            I($"mov {Destino(c.Resultado)}, ax");
        }

        private void GenerarAsignacion(Cuadruplo c)
        {
            string dst = Destino(c.Resultado);
            if (EsConstante(c.Arg1))
                I($"mov {dst}, {Op(c.Arg1)}");
            else
            {
                I($"mov ax, {Op(c.Arg1)}");
                I($"mov {dst}, ax");
            }
        }

        private void GenerarInt2Real(Cuadruplo c)
        {
            if (EsConstante(c.Arg1))
            {
                long v = long.Parse(c.Arg1, CultureInfo.InvariantCulture) * 10;
                if (v < -32768 || v > 32767)
                    Advertencias.Add($"La constante {c.Arg1} convertida a real (x10) no cabe en 16 bits.");
                I($"mov {c.Resultado}, {v}");
            }
            else
            {
                I($"mov ax, {Op(c.Arg1)}");
                I("mov bx, 10");
                I("imul bx");
                I($"mov {Destino(c.Resultado)}, ax");
            }
        }

        private void GenerarSumaResta(Cuadruplo c)
        {
            string m = c.Operador == "+" ? "add" : "sub";
            I($"mov ax, {Op(c.Arg1)}");
            I($"{m} ax, {Op(c.Arg2)}");
            I($"mov {Destino(c.Resultado)}, ax");
        }

        private void GenerarMultiplicacion(Cuadruplo c)
        {
            I($"mov ax, {Op(c.Arg1)}");
            I($"mov bx, {Op(c.Arg2)}");
            I("imul bx");
            if (TipoDe(c.Resultado) == TipoDato.Real)
            {
                // (a10)(b10) = r100 en DX:AX -> dividir entre 10 para volver a x10.
                I("mov bx, 10");
                I("idiv bx");
            }
            I($"mov {Destino(c.Resultado)}, ax");
        }

        private void GenerarDivision(Cuadruplo c)
        {
            I($"mov ax, {Op(c.Arg1)}");
            if (TipoDe(c.Resultado) == TipoDato.Real)
            {
                // (a*10)10 = a100 en DX:AX (IMUL extiende el signo a DX).
                I("mov bx, 10");
                I("imul bx");
                I($"mov bx, {Op(c.Arg2)}");
            }
            else
            {
                I("cwd");
                I($"mov bx, {Op(c.Arg2)}");
            }
            I("idiv bx");
            I($"mov {Destino(c.Resultado)}, ax");
        }

        private static string SaltoCondicional(string op) => op switch
        {
            "<" => "jl",
            "<=" => "jle",
            ">" => "jg",
            ">=" => "jge",
            "=" => "je",
            "<>" => "jne",
            _ => throw new InvalidOperationException($"Operador relacional invalido: {op}")
        };

        private void GenerarRelacional(Cuadruplo c)
        {
            int k = ++_k;
            I($"mov ax, {Op(c.Arg1)}");
            I($"cmp ax, {Op(c.Arg2)}");
            I($"{SaltoCondicional(c.Operador)} cierto{k}");
            I($"mov {c.Resultado}, 0");
            I($"jmp finc{k}");
            Etiqueta($"cierto{k}");
            I($"mov {c.Resultado}, 1");
            Etiqueta($"finc{k}");
        }

        private void GenerarIfFalse(Cuadruplo c)
        {
            // Forma segura: jne salta siempre corto; jmp alcanza cualquier distancia.
            int k = ++_k;
            I($"cmp {c.Arg1}, 0");
            I($"jne sigue{k}");
            I($"jmp {c.Resultado}");
            Etiqueta($"sigue{k}");
        }

        private void GenerarPrint(Cuadruplo c)
        {
            if (EsCadena(c.Arg1))
            {
                int n = _cadenas.IndexOf(QuitarComillas(c.Arg1)) + 1;
                I($"mov dx, offset msg{n}");
                I("call PRINT_STR");
            }
            else
            {
                I($"mov ax, {Op(c.Arg1)}");
                I(TipoDe(c.Arg1) == TipoDato.Real ? "call PRINT_REAL" : "call PRINT_INT");
            }
            I("call PRINT_NL");
        }

        // ============================================================
        // Mapa de memoria y archivo final
        // ============================================================

        private static string NombreTipo(TipoDato t) => t.ToString().ToLowerInvariant();

        private void ConstruirMapaMemoria()
        {
            MapaMemoria.Clear();
            int off = 0;

            foreach (string v in _variables)
            {
                MapaMemoria.Add(new EntradaMemoria
                { Nombre = "v_" + v, Desplazamiento = off, Tipo = NombreTipo(_tiposVariables[v]), Clase = "variable" });
                off += 2;
            }

            foreach (string t in _tiposTemporales.Keys.OrderBy(x => int.Parse(x.Substring(1))))
            {
                MapaMemoria.Add(new EntradaMemoria
                { Nombre = t, Desplazamiento = off, Tipo = NombreTipo(_tiposTemporales[t]), Clase = "temporal" });
                off += 2;
            }

            for (int i = 0; i < _cadenas.Count; i++)
            {
                MapaMemoria.Add(new EntradaMemoria
                { Nombre = $"msg{i + 1}", Desplazamiento = off, Tipo = "cadena", Clase = "cadena" });
                off += _cadenas[i].Length + 1; // + terminador '$'
            }

            if (_usaErrEntero)
            {
                MapaMemoria.Add(new EntradaMemoria
                { Nombre = "err_entero", Desplazamiento = off, Tipo = "cadena", Clase = "cadena" });
                off += TextoErrEntero.Length + 1;
            }

            if (_usaErrReal)
            {
                MapaMemoria.Add(new EntradaMemoria
                { Nombre = "err_real", Desplazamiento = off, Tipo = "cadena", Clase = "cadena" });
                off += TextoErrReal.Length + 1;
            }
        }

        // db 'texto', '$'  (un '$' dentro del texto se emite como 24h)
        private static string DefinirCadena(string texto)
        {
            var partes = new List<string>();
            var actual = new StringBuilder();
            foreach (char ch in texto)
            {
                if (ch == '$')
                {
                    if (actual.Length > 0) { partes.Add($"'{actual}'"); actual.Clear(); }
                    partes.Add("24h");
                }
                else actual.Append(ch);
            }
            if (actual.Length > 0) partes.Add($"'{actual}'");
            partes.Add("'$'");
            return string.Join(", ", partes);
        }

        private string ArmarArchivo()
        {
            var sb = new StringBuilder();
            sb.AppendLine("; Codigo objeto generado a partir de los cuadruplos (Fase 6)");
            sb.AppendLine(".model small");
            sb.AppendLine(".stack 100h");
            sb.AppendLine(".data");
            foreach (string v in _variables)
                sb.AppendLine($"    v_{v,-12} dw 0        ; {NombreTipo(_tiposVariables[v])}");
            foreach (string t in _tiposTemporales.Keys.OrderBy(x => int.Parse(x.Substring(1))))
                sb.AppendLine($"    {t,-14} dw 0        ; temporal {NombreTipo(_tiposTemporales[t])}");
            for (int i = 0; i < _cadenas.Count; i++)
                sb.AppendLine($"    msg{i + 1,-11} db {DefinirCadena(_cadenas[i])}");
            if (_usaErrEntero)
                sb.AppendLine($"    err_entero     db {DefinirCadena(TextoErrEntero)}");
            if (_usaErrReal)
                sb.AppendLine($"    err_real       db {DefinirCadena(TextoErrReal)}");
            sb.AppendLine(".code");
            sb.AppendLine("main proc");
            sb.AppendLine("    mov ax, @data");
            sb.AppendLine("    mov ds, ax");
            sb.AppendLine();
            foreach (string linea in _codigo) sb.AppendLine(linea);
            sb.AppendLine();
            sb.AppendLine("    mov ax, 4C00h");
            sb.AppendLine("    int 21h");
            sb.AppendLine("main endp");
            sb.AppendLine();
            sb.AppendLine(Biblioteca);
            sb.AppendLine("end main");
            return sb.ToString();
        }

        // ============================================================
        // Biblioteca de apoyo (INT 21h)
        // ============================================================

        private const string Biblioteca = """
; ================= BIBLIOTECA DE APOYO (INT 21h) =================
READ_INT proc              ; lee entero con signo -> AX. CF=0 si es valido, CF=1 si no
    push bx
    push cx
    push dx
    push si
    push di
    xor bx, bx             ; acumulador (sin signo)
    xor cx, cx             ; CX = 1 si negativo
    xor si, si             ; SI = 1 si hubo error
    xor di, di             ; DI = cantidad de digitos leidos
    mov ah, 01h
    int 21h
    cmp al, '-'
    jne ri_dig
    mov cx, 1
ri_sig:
    mov ah, 01h
    int 21h
ri_dig:
    cmp al, 13             ; Enter termina
    je ri_fin
    cmp si, 0
    jne ri_sig             ; ya hay error: solo se consume hasta el Enter
    cmp al, '0'
    jb ri_malo             ; no es digito
    cmp al, '9'
    ja ri_malo
    sub al, '0'
    mov ah, 0
    inc di
    push ax
    mov ax, 10
    mul bx                 ; DX:AX = acumulador * 10
    mov bx, ax
    pop ax
    cmp dx, 0
    jne ri_malo            ; desbordo 16 bits
    add bx, ax
    jc ri_malo             ; desbordo 16 bits
    jmp ri_sig
ri_malo:
    mov si, 1
    jmp ri_sig
ri_fin:
    cmp si, 0
    jne ri_err
    cmp di, 0
    je ri_err              ; no hubo ningun digito
    cmp cx, 0
    jne ri_neg
    cmp bx, 7FFFh
    ja ri_err              ; positivo: maximo 32767
    mov ax, bx
    jmp ri_salir
ri_neg:
    cmp bx, 8000h
    ja ri_err              ; negativo: maximo 32768
    mov ax, bx
    neg ax                 ; 8000h queda como -32768
    jmp ri_salir
ri_err:
    xor ax, ax
    mov si, 1
ri_salir:
    mov dl, 10             ; avance de linea tras el Enter
    push ax
    mov ah, 02h
    int 21h
    pop ax
    shr si, 1              ; CF = SI (1 = error, 0 = valido)
    pop di
    pop si
    pop dx
    pop cx
    pop bx
    ret
READ_INT endp


READ_REAL proc             ; lee real x10 con signo -> AX ("15.5" -> 155, "15" -> 150). CF=0 valido, CF=1 invalido
    push bx
    push cx
    push dx
    push si
    push di
    push bp
    xor bx, bx             ; acumulador (x10, sin signo)
    xor cx, cx             ; CL = 1 si negativo, CH = 1 despues del punto
    xor si, si             ; SI = 1 si hubo error
    xor di, di             ; DI = digitos de la parte entera
    xor bp, bp             ; BP = 1 si ya se leyo el primer decimal
    mov ah, 01h
    int 21h
    cmp al, '-'
    jne rr_int
    mov cl, 1
rr_sig:
    mov ah, 01h
    int 21h
rr_int:
    cmp al, 13             ; Enter termina
    je rr_enter
    cmp si, 0
    jne rr_sig             ; ya hay error: solo se consume hasta el Enter
    cmp ch, 1
    je rr_dec              ; ya paso el punto decimal
    cmp al, '.'
    je rr_punto
    cmp al, '0'
    jb rr_malo             ; no es digito
    cmp al, '9'
    ja rr_malo
    sub al, '0'
    mov ah, 0
    inc di
    push ax
    mov ax, 10
    mul bx                 ; DX:AX = acumulador * 10
    mov bx, ax
    pop ax
    cmp dx, 0
    jne rr_malo            ; desbordo 16 bits
    add bx, ax
    jc rr_malo             ; desbordo 16 bits
    jmp rr_sig
rr_punto:
    cmp di, 0
    je rr_malo             ; ".5": falta la parte entera
    mov ch, 1
    mov ax, 10
    mul bx                 ; deja la parte entera escalada x10
    mov bx, ax
    cmp dx, 0
    jne rr_malo
    jmp rr_sig
rr_dec:
    cmp al, '0'
    jb rr_malo             ; incluye un segundo punto
    cmp al, '9'
    ja rr_malo
    cmp bp, 0
    jne rr_sig             ; decimales extra: se validan pero se descartan
    mov bp, 1
    sub al, '0'
    mov ah, 0
    add bx, ax             ; primer decimal
    jc rr_malo
    jmp rr_sig
rr_malo:
    mov si, 1
    jmp rr_sig
rr_enter:
    cmp si, 0
    jne rr_err
    cmp di, 0
    je rr_err              ; no hubo parte entera
    cmp ch, 1
    je rr_fdec
    mov ax, 10             ; sin punto: escalar x10
    mul bx
    mov bx, ax
    cmp dx, 0
    jne rr_err
    jmp rr_rango
rr_fdec:
    cmp bp, 0
    je rr_err              ; "15.": falta el decimal
rr_rango:
    cmp cl, 0
    jne rr_neg
    cmp bx, 7FFFh
    ja rr_err              ; positivo: maximo 3276.7
    mov ax, bx
    jmp rr_salir
rr_neg:
    cmp bx, 8000h
    ja rr_err              ; negativo: maximo -3276.8
    mov ax, bx
    neg ax
    jmp rr_salir
rr_err:
    xor ax, ax
    mov si, 1
rr_salir:
    mov dl, 10             ; avance de linea tras el Enter
    push ax
    mov ah, 02h
    int 21h
    pop ax
    shr si, 1              ; CF = SI (1 = error, 0 = valido)
    pop bp
    pop di
    pop si
    pop dx
    pop cx
    pop bx
    ret
READ_REAL endp


PRINT_STR proc             ; DX = offset de cadena terminada en '$'
    push ax
    mov ah, 09h
    int 21h
    pop ax
    ret
PRINT_STR endp


PRINT_NL proc
    push ax
    push dx
    mov ah, 02h
    mov dl, 13
    int 21h
    mov dl, 10
    int 21h
    pop dx
    pop ax
    ret
PRINT_NL endp


PRINT_UINT proc            ; imprime AX como entero SIN signo (0..65535)
    push ax
    push bx
    push cx
    push dx
    xor cx, cx
    mov bx, 10
pu_div:
    xor dx, dx
    div bx                 ; division sin signo: soporta 32768 (8000h)
    push dx
    inc cx
    cmp ax, 0
    jne pu_div
pu_out:
    pop dx
    add dl, '0'
    mov ah, 02h
    int 21h
    loop pu_out
    pop dx
    pop cx
    pop bx
    pop ax
    ret
PRINT_UINT endp


PRINT_INT proc             ; imprime AX como entero CON signo (-32768..32767)
    push ax
    push dx
    cmp ax, 0
    jge pi_pos
    push ax
    mov dl, '-'
    mov ah, 02h
    int 21h
    pop ax
    neg ax                 ; si AX = -32768 (8000h), queda 8000h (32768 sin signo)
pi_pos:
    call PRINT_UINT        ; imprime la magnitud sin volver a revisar signo
    pop dx
    pop ax
    ret
PRINT_INT endp


PRINT_REAL proc            ; AX = valor x10 -> "ent.d" (-3276.8..3276.7)
    push ax
    push bx
    push dx
    cmp ax, 0
    jge pr_pos
    push ax
    mov dl, '-'
    mov ah, 02h
    int 21h
    pop ax
    neg ax                 ; si AX = -32768, queda 32768 sin signo
pr_pos:
    xor dx, dx
    mov bx, 10
    div bx                 ; AX = parte entera, DX = decimal (division sin signo)
    push dx
    call PRINT_UINT        ; imprime parte entera sin volver a revisar signo
    mov dl, '.'
    mov ah, 02h
    int 21h
    pop dx
    add dl, '0'
    mov ah, 02h
    int 21h
    pop dx
    pop bx
    pop ax
    ret
PRINT_REAL endp
""";
    }
}