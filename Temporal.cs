#nullable enable
namespace LexerProject
{
    /// <summary>
    /// Registra un temporal producido por el generador de codigo intermedio.
    /// El generador asigna nombres consecutivos (t1, t2, ...).
    /// </summary>
    public class Temporal
    {
        public string Nombre { get; set; } = string.Empty;
        public TipoDato Tipo { get; set; }
        public int CuadruploCreacion { get; set; }
    }
}
