using Microsoft.Maui.Graphics;

namespace Roomi.Presentation.Games.Timbiriche;

public partial class TimbirichePage : ContentPage, IDrawable
{
    private TimbiricheViewModel? _vm;
    private System.ComponentModel.PropertyChangedEventHandler? _vmHandler;
    private IDispatcherTimer? _animTimer;
    private bool _eventsAttached;

    private float _cellSize = 60f;
    private float _padding = 24f;
    private const float DotRadius = 7f;
    private const float LineHitRadius = 18f;
    private const float LineThickness = 6f;
    private const double GlowMs = 700;

    public TimbirichePage(TimbiricheViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
        _vmHandler = (_, _) => GameCanvas.Invalidate();
        AttachEvents();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        AttachEvents();
        await Roomi.Presentation.Games.GamePageTransitions.EnterAsync(this);
        if (_vm != null)
            await _vm.InitializeAsync();
        _animTimer ??= Dispatcher.CreateTimer();
        _animTimer.Interval = TimeSpan.FromMilliseconds(33);
        _animTimer.Tick -= OnAnimTick;
        _animTimer.Tick += OnAnimTick;
        _animTimer.Start();
    }

    private void OnAnimTick(object? sender, EventArgs e)
    {
        if (_vm == null) return;
        var now = DateTime.UtcNow;
        foreach (var box in _vm.Boxes)
        {
            if (box.CapturedAt.HasValue && (now - box.CapturedAt.Value).TotalMilliseconds < GlowMs)
            {
                GameCanvas.Invalidate();
                return;
            }
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        DetachEvents();
        _animTimer?.Stop();
        _vm?.OnDisappearing();
    }

    private void AttachEvents()
    {
        if (_eventsAttached || _vm == null || _vmHandler == null) return;
        _vm.PropertyChanged += _vmHandler;
        _eventsAttached = true;
    }

    private void DetachEvents()
    {
        if (!_eventsAttached || _vm == null || _vmHandler == null) return;
        _vm.PropertyChanged -= _vmHandler;
        _eventsAttached = false;
    }

    private void GameCanvas_SizeChanged(object? sender, EventArgs e)
    {
        if (_vm == null) return;
        RecalculateLayout();
        GameCanvas.Invalidate();
    }

    private void RecalculateLayout()
    {
        if (_vm == null) return;
        double w = GameCanvas.Width;
        double h = GameCanvas.Height;
        if (w <= 0 || h <= 0) return;

        int n = _vm.GridSize;
        float available = (float)Math.Min(w, h);
        _padding = Math.Max(16f, available * 0.06f);
        _cellSize = (available - _padding * 2) / Math.Max(1, n - 1);
    }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        if (_vm == null) return;
        RecalculateLayout();

        int n = _vm.GridSize;
        float gridSize = _cellSize * (n - 1);
        float offsetX = (dirtyRect.Width - gridSize) / 2;
        float offsetY = (dirtyRect.Height - gridSize) / 2;

        // Box fills + glow rings
        var now = DateTime.UtcNow;
        foreach (var box in _vm.Boxes)
        {
            if (box.Owner == 0) continue;
            float x = offsetX + box.Col * _cellSize;
            float y = offsetY + box.Row * _cellSize;

            // Glow halo when newly captured
            if (box.CapturedAt.HasValue)
            {
                double age = (now - box.CapturedAt.Value).TotalMilliseconds;
                if (age < GlowMs)
                {
                    float t = (float)(age / GlowMs);
                    float glow = (1 - t);
                    var ownerColor = box.Owner == 1
                        ? TimbiricheViewModel.Player1Color
                        : TimbiricheViewModel.Player2Color;
                    canvas.FillColor = new Color(ownerColor.Red, ownerColor.Green, ownerColor.Blue, glow * 0.45f);
                    float pad = -10 * glow;
                    canvas.FillRoundedRectangle(x + pad, y + pad, _cellSize - 2 * pad, _cellSize - 2 * pad, 10);
                }
            }

            canvas.FillColor = box.Color;
            canvas.FillRoundedRectangle(x + 4, y + 4, _cellSize - 8, _cellSize - 8, 6);

            canvas.FontColor = box.Owner == 1
                ? TimbiricheViewModel.Player1Color
                : TimbiricheViewModel.Player2Color;
            canvas.FontSize = _cellSize * 0.36f;
            canvas.DrawString(
                box.Owner == 1 ? "P1" : "P2",
                x, y, _cellSize, _cellSize,
                HorizontalAlignment.Center, VerticalAlignment.Center);
        }

        // Horizontal lines
        foreach (var line in _vm.HorizontalLines)
        {
            float x1 = offsetX + line.Col * _cellSize + DotRadius;
            float y  = offsetY + line.Row * _cellSize;
            float x2 = offsetX + (line.Col + 1) * _cellSize - DotRadius;
            canvas.StrokeColor = line.IsOwned ? line.OwnerColor : TimbiricheViewModel.LineIdle;
            canvas.StrokeSize = line.IsOwned ? LineThickness : 2.5f;
            canvas.StrokeLineCap = LineCap.Round;
            canvas.DrawLine(x1, y, x2, y);
        }

        // Vertical lines
        foreach (var line in _vm.VerticalLines)
        {
            float x  = offsetX + line.Col * _cellSize;
            float y1 = offsetY + line.Row * _cellSize + DotRadius;
            float y2 = offsetY + (line.Row + 1) * _cellSize - DotRadius;
            canvas.StrokeColor = line.IsOwned ? line.OwnerColor : TimbiricheViewModel.LineIdle;
            canvas.StrokeSize = line.IsOwned ? LineThickness : 2.5f;
            canvas.StrokeLineCap = LineCap.Round;
            canvas.DrawLine(x, y1, x, y2);
        }

        // Dots with subtle outer ring
        for (int r = 0; r < n; r++)
        {
            for (int c = 0; c < n; c++)
            {
                float x = offsetX + c * _cellSize;
                float y = offsetY + r * _cellSize;
                canvas.FillColor = Color.FromArgb("#33FFFFFF");
                canvas.FillCircle(x, y, DotRadius + 2);
                canvas.FillColor = TimbiricheViewModel.DotColor;
                canvas.FillCircle(x, y, DotRadius);
            }
        }
    }

    private async void OnCanvasTapped(object sender, TappedEventArgs e)
    {
        if (_vm == null) return;
        var pos = e.GetPosition(GameCanvas);
        if (pos == null) return;

        RecalculateLayout();
        int n = _vm.GridSize;
        float gridSize = _cellSize * (n - 1);
        float offsetX = ((float)GameCanvas.Width - gridSize) / 2;
        float offsetY = ((float)GameCanvas.Height - gridSize) / 2;

        float tapX = (float)pos.Value.X;
        float tapY = (float)pos.Value.Y;

        LineCell? best = null;
        float bestDist = LineHitRadius;

        foreach (var line in _vm.HorizontalLines)
        {
            if (line.IsOwned) continue;
            float mx = offsetX + (line.Col + 0.5f) * _cellSize;
            float my = offsetY + line.Row * _cellSize;
            float dx = Math.Abs(tapX - mx);
            float dy = Math.Abs(tapY - my);
            if (dx < _cellSize / 2 && dy < bestDist)
            {
                best = line;
                bestDist = dy;
            }
        }

        foreach (var line in _vm.VerticalLines)
        {
            if (line.IsOwned) continue;
            float mx = offsetX + line.Col * _cellSize;
            float my = offsetY + (line.Row + 0.5f) * _cellSize;
            float dx = Math.Abs(tapX - mx);
            float dy = Math.Abs(tapY - my);
            if (dy < _cellSize / 2 && dx < bestDist)
            {
                best = line;
                bestDist = dx;
            }
        }

        if (best != null)
        {
            try
            {
                await _vm.TapLineCommand.ExecuteAsync(best);
                GameCanvas.Invalidate();
            }
            catch
            {
                // Keep the canvas responsive even if a command is interrupted by navigation.
            }
        }
    }
}
