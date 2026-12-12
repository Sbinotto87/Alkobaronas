using Alkobaronas.Models;

namespace Alkobaronas.Models
{
    public record HomeViewModel(IReadOnlyList<Kategorija> Categories, IReadOnlyList<Preke> Products);

    public record CartViewModel(IReadOnlyList<CartLine> Lines, Adresas? Address)
    {
        public decimal Subtotal => Lines.Sum(l => l.Suma);
        public bool HasStockProblem => Lines.Any(l => l.Kiekis > l.Likutis);
    }
}
