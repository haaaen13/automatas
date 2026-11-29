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
    /// etiquetas del cuadruplo (L1, L2...), cierto_k / finc_k / sigue_k.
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
        private int _k = 0;                                             // contador de comparaciones / saltos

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

            ValidarNombres();

            foreach (Cuadruplo c in _cuadruplos)
            {
                Comentario(c);
                switch (c.Operador)
                {
                    case "read": GenerarLeer(c); break;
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

        private void GenerarLeer(Cuadruplo c)
        {
            I("call READ_INT");
            if (TipoDe(c.Resultado) == TipoDato.Real)
            {
                I("mov bx, 10");
                I("imul bx");
            }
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
                // (a*10)*(b*10) = r*100: se divide entre 10 para volver a x10.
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
                // (a*10)/(b*10) = r: se multiplica antes por 10 para conservar x10.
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
READ_INT proc              ; lee entero con signo -> AX
    push bx
    push cx
    push dx
    xor bx, bx             ; acumulador
    xor cx, cx             ; CX = 1 si negativo
    mov ah, 01h
    int 21h
    cmp al, '-'
    jne ri_dig
    mov cx, 1
    mov ah, 01h
    int 21h
ri_dig:
    cmp al, 13             ; Enter termina
    je ri_fin
    sub al, '0'
    mov ah, 0
    push ax
    mov ax, 10
    mul bx                 ; AX = acumulador * 10
    mov bx, ax
    pop ax
    add bx, ax
    mov ah, 01h
    int 21h
    jmp ri_dig
ri_fin:
    mov ax, bx
    cmp cx, 0
    je ri_pos
    neg ax
ri_pos:
    mov dl, 10             ; avance de linea tras el Enter
    push ax
    mov ah, 02h
    int 21h
    pop ax
    pop dx
    pop cx
    pop bx
    ret
READ_INT endp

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

PRINT_INT proc             ; imprime AX como entero con signo
    push ax
    push bx
    push cx
    push dx
    cmp ax, 0
    jge pi_pos
    push ax
    mov dl, '-'
    mov ah, 02h
    int 21h
    pop ax
    neg ax
pi_pos:
    xor cx, cx
    mov bx, 10
pi_div:
    xor dx, dx
    div bx
    push dx
    inc cx
    cmp ax, 0
    jne pi_div
pi_out:
    pop dx
    add dl, '0'
    mov ah, 02h
    int 21h
    loop pi_out
    pop dx
    pop cx
    pop bx
    pop ax
    ret
PRINT_INT endp

PRINT_REAL proc            ; AX = valor x10 -> "ent.d"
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
    neg ax
pr_pos:
    xor dx, dx
    mov bx, 10
    div bx                 ; AX = parte entera, DX = decimal
    push dx
    call PRINT_INT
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
