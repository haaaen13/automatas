#nullable enable
namespace LexerProject
{
    /// <summary>
    /// Representa una instruccion del codigo intermedio.
    /// Su formato es (Operador, Arg1, Arg2, Resultado).
    /// </summary>
    public class Cuadruplo
    {
        public int Numero { get; set; }
        public string Operador { get; set; } = string.Empty;
        public string Arg1 { get; set; } = string.Empty;
        public string Arg2 { get; set; } = string.Empty;
        public string Resultado { get; set; } = string.Empty;
    }
}
