using Microsoft.Maui.Graphics;
using System.ComponentModel;

namespace Roomi.Presentation.Games.TicTacToe;

public partial class TicTacToePage : ContentPage, IDrawable
{
    private readonly TicTacToeViewModel _vm;
    private bool _eventsAttached;

    private const float CellSize = 96f;
    private const float CellSpacing = 8f;

    public TicTacToePage(TicTacToeViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
        AttachEvents();
    }

    private void AttachEvents()
    {
        if (_eventsAttached) return;
        _vm.PropertyChanged += OnVmPropertyChanged;
        _eventsAttached = true;
    }

    private void DetachEvents()
    {
        if (!_eventsAttached) return;
        _vm.PropertyChanged -= OnVmPropertyChanged;
        _eventsAttached = false;
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TicTacToeViewModel.WinningCells)
                            or nameof(TicTacToeViewModel.IsGameOver))
        {
            StrikeOverlay?.Invalidate();
            if (_vm.IsGameOver)
                _ = Roomi.Presentation.Games.GamePageTransitions.PulseAsync(BoardRoot, 1.025);
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        AttachEvents();
        await Roomi.Presentation.Games.GamePageTransitions.EnterAsync(this);
        try { await _vm.InitializeAsync(); } catch { }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _vm.OnDisappearing();
        DetachEvents();
    }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        var win = _vm.WinningCells;
        if (!_vm.IsGameOver || win == null) return;
        // Find first/last winning indices
        int first = -1, last = -1;
        for (int i = 0; i < 9; i++)
        {
            if (win[i])
            {
                if (first == -1) first = i;
                last = i;
            }
        }
        if (first < 0 || last < 0 || first == last) return;

        var (sx, sy) = CellCenter(first, dirtyRect);
        var (ex, ey) = CellCenter(last, dirtyRect);

        // Glow shadow
        canvas.StrokeColor = Color.FromArgb("#5510B981");
        canvas.StrokeSize = 18;
        canvas.StrokeLineCap = LineCap.Round;
        canvas.DrawLine(sx, sy, ex, ey);

        // Main strike line
        canvas.StrokeColor = Color.FromArgb("#10B981");
        canvas.StrokeSize = 8;
        canvas.StrokeLineCap = LineCap.Round;
        canvas.DrawLine(sx, sy, ex, ey);

        // Highlight nodes
        canvas.FillColor = Color.FromArgb("#F0F6FC");
        canvas.FillCircle(sx, sy, 5);
        canvas.FillCircle(ex, ey, 5);
    }

    private static (float, float) CellCenter(int index, RectF rect)
    {
        int row = index / 3;
        int col = index % 3;
        // BoardRoot is a compact square grid; keep these numbers aligned with TicTacToePage.xaml.
        // Center of cell (col, row) = leftPadding + col*(CellSize+CellSpacing) + CellSize/2
        float totalGrid = CellSize * 3 + CellSpacing * 2;
        float padX = (rect.Width - totalGrid) / 2;
        float padY = (rect.Height - totalGrid) / 2;
        float x = padX + col * (CellSize + CellSpacing) + CellSize / 2;
        float y = padY + row * (CellSize + CellSpacing) + CellSize / 2;
        return (x, y);
    }
}
