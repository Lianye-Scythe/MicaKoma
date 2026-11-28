using System.Windows;
using System.Windows.Controls;
using MicaKoma.Models;

namespace MicaKoma.Views;

// Rebinding a recycled row keeps the buttons, text and cover controls alive.
public sealed class ShelfRow : StackPanel
{
    public DataTemplate? CardTemplate { get; set; }
    public ShelfRow()
    {
        Orientation = Orientation.Horizontal;
        DataContextChanged += (_, _) => BindCards();
    }
    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        BindCards();
    }
    private void BindCards()
    {
        if (CardTemplate == null || DataContext is not Book[] row) return;
        while (Children.Count < row.Length)
            Children.Add(new ContentPresenter { ContentTemplate = CardTemplate });
        for (int i = 0; i < Children.Count; i++)
        {
            var card = (ContentPresenter)Children[i];
            card.Content = i < row.Length ? row[i] : null;
            card.Visibility = i < row.Length ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
