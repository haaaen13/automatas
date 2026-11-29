#nullable enable
namespace LexerProject
{
    /// <summary>
    /// Representa el lugar (constante, identificador o temporal)
    /// donde esta disponible el resultado de una expresion.
    /// </summary>
    public class Lugar
    {
        public string Nombre { get; set; }
        public TipoDato Tipo { get; set; }

        public Lugar(string nombre, TipoDato tipo)
        {
            Nombre = nombre;
            Tipo = tipo;
        }
    }
}
