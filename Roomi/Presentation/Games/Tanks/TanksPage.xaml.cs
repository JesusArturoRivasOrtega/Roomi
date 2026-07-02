using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using GraphicsImage = Microsoft.Maui.Graphics.IImage;

namespace Roomi.Presentation.Games.Tanks;

public partial class TanksPage : ContentPage, IDrawable
{
    private TanksViewModel? _vm;
    private GraphicsImage? _fieldImage;
    private GraphicsImage? _playerTankImage;
    private GraphicsImage? _enemyTankImage;
    private GraphicsImage? _crateImage;
    private GraphicsImage? _barricadeImage;
    private bool _assetsLoaded;
    private int _activeOwner;
    private bool _eventsAttached;
    private const float TankSize = TanksViewModel.TankSize;
    private const float BulletSize = TanksViewModel.BulletSize;
    private const float CanvasW = TanksViewModel.CanvasW;
    private const float CanvasH = TanksViewModel.CanvasH;

    public TanksPage(TanksViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
        AttachEvents();
    }

    private void OnRedraw()
    {
        if (Dispatcher.IsDispatchRequired)
            Dispatcher.Dispatch(() => GameCanvas?.Invalidate());
        else
            GameCanvas?.Invalidate();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        AttachEvents();
        await Roomi.Presentation.Games.GamePageTransitions.EnterAsync(this);
        await LoadCanvasAssetsAsync();
        if (_vm != null) await _vm.InitializeOnlineAsync();
        _vm?.StartGame();
        GameCanvas?.Invalidate();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (_activeOwner != 0)
            _vm?.SetHolding(_activeOwner, false);
        _activeOwner = 0;
        DetachEvents();
        if (_vm != null)
        {
            _vm.Stop();
        }
    }

    private void AttachEvents()
    {
        if (_vm == null || _eventsAttached) return;

        _vm.Redraw += OnRedraw;
        GameCanvas.StartInteraction += OnCanvasStartInteraction;
        GameCanvas.DragInteraction += OnCanvasDragInteraction;
        GameCanvas.EndInteraction += OnCanvasEndInteraction;
        GameCanvas.CancelInteraction += OnCanvasCancelInteraction;
        _eventsAttached = true;
    }

    private void DetachEvents()
    {
        if (_vm == null || !_eventsAttached) return;

        _vm.Redraw -= OnRedraw;
        GameCanvas.StartInteraction -= OnCanvasStartInteraction;
        GameCanvas.DragInteraction -= OnCanvasDragInteraction;
        GameCanvas.EndInteraction -= OnCanvasEndInteraction;
        GameCanvas.CancelInteraction -= OnCanvasCancelInteraction;
        _eventsAttached = false;
    }

    private void OnCanvasStartInteraction(object? sender, TouchEventArgs e)
    {
        if (_vm == null || e.Touches.Length == 0) return;
        var touch = e.Touches[0];
        _activeOwner = _vm.Mode == Roomi.Core.Constants.GameConstants.ModeLocalMultiplayer && touch.Y < GameCanvas.Height / 2
            ? 2
            : 1;
        _vm.SetHolding(_activeOwner, true);
    }

    private void OnCanvasDragInteraction(object? sender, TouchEventArgs e)
    {
        if (_vm == null || e.Touches.Length == 0 || _activeOwner == 0)
            return;

        // The control area is split only to choose who owns the press.
        // Once a press starts, that tank keeps the control even if the finger crosses the middle.
        _vm.SetHolding(_activeOwner, true);
    }

    private void OnCanvasEndInteraction(object? sender, TouchEventArgs e)
    {
        if (_vm == null || _activeOwner == 0) return;
        _vm.SetHolding(_activeOwner, false);
        _activeOwner = 0;
    }

    private void OnCanvasCancelInteraction(object? sender, EventArgs e)
    {
        if (_vm == null || _activeOwner == 0) return;
        _vm.SetHolding(_activeOwner, false);
        _activeOwner = 0;
    }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        if (_vm == null) return;

        float sx = dirtyRect.Width / CanvasW;
        float sy = dirtyRect.Height / CanvasH;
        float s = Math.Min(sx, sy);
        float offsetX = (dirtyRect.Width - CanvasW * s) / 2;
        float offsetY = (dirtyRect.Height - CanvasH * s) / 2;

        canvas.SaveState();
        canvas.Translate(offsetX, offsetY);
        canvas.Scale(s, s);

        DrawBackground(canvas);
        DrawDecorations(canvas, _vm.Decorations);
        DrawObstacles(canvas, _vm.Obstacles);
        if (!_vm.IsOnlineMode) DrawSplitGuide(canvas);

        if (!_vm.Tank1.IsDead) DrawTank(canvas, _vm.Tank1, _playerTankImage);
        if (!_vm.Tank2.IsDead) DrawTank(canvas, _vm.Tank2, _enemyTankImage);

        lock (_vm.Bullets)
        {
            foreach (var b in _vm.Bullets)
            {
                // Smoke trail
                canvas.StrokeColor = Color.FromArgb(b.Owner == 1 ? "#66A855F7" : "#66EF4444");
                canvas.StrokeSize = BulletSize * 1.6f;
                canvas.StrokeLineCap = LineCap.Round;
                canvas.DrawLine(b.PrevX, b.PrevY, b.X, b.Y);

                // Bullet glow
                canvas.FillColor = Color.FromArgb("#33FFFFFF");
                canvas.FillCircle(b.X, b.Y, BulletSize + 3);
                // Bullet core
                canvas.FillColor = Color.FromArgb(b.Owner == 1 ? "#FBBF24" : "#FCD34D");
                canvas.FillCircle(b.X, b.Y, BulletSize);
                // White hot center
                canvas.FillColor = Color.FromArgb("#FFFFFF");
                canvas.FillCircle(b.X, b.Y, BulletSize * 0.45f);
            }
        }

        lock (_vm.Particles)
        {
            foreach (var p in _vm.Particles)
            {
                float alpha = Math.Clamp(p.Life / Math.Max(0.001f, p.MaxLife), 0f, 1f);
                var c = p.Color;
                canvas.FillColor = new Color(c.Red, c.Green, c.Blue, alpha);
                canvas.FillCircle(p.X, p.Y, p.Size);
            }
        }

        if (_vm.FlashAlpha > 0.01)
        {
            canvas.FillColor = new Color(1f, 1f, 1f, (float)_vm.FlashAlpha);
            canvas.FillRectangle(0, 0, CanvasW, CanvasH);
        }

        canvas.RestoreState();
    }

    private async Task LoadCanvasAssetsAsync()
    {
        if (_assetsLoaded) return;

        _fieldImage = await LoadImageAsync("tanks_field_background_clean.png");
        _playerTankImage = await LoadImageAsync("sprite_tank_player.png");
        _enemyTankImage = await LoadImageAsync("sprite_tank_enemy.png");
        _crateImage = await LoadImageAsync("obstacle_crate.png");
        _barricadeImage = await LoadImageAsync("obstacle_barricade.png");
        _assetsLoaded = true;
    }

    private static async Task<GraphicsImage?> LoadImageAsync(string fileName)
    {
        try
        {
            await using var stream = await FileSystem.OpenAppPackageFileAsync(fileName);
            return PlatformImage.FromStream(stream);
        }
        catch
        {
            return null;
        }
    }

    private void DrawBackground(ICanvas canvas)
    {
        if (_fieldImage != null)
        {
            canvas.DrawImage(_fieldImage, 0, 0, CanvasW, CanvasH);
            canvas.StrokeColor = Color.FromArgb("#536044");
            canvas.StrokeSize = 2;
            canvas.DrawRectangle(1, 1, CanvasW - 2, CanvasH - 2);
            return;
        }

        DrawFallbackBackground(canvas);
    }

    private static void DrawSplitGuide(ICanvas canvas)
    {
        canvas.StrokeColor = Color.FromArgb("#33FFFFFF");
        canvas.StrokeSize = 1.2f;
        canvas.StrokeDashPattern = [8, 8];
        canvas.DrawLine(12, CanvasH / 2, CanvasW - 12, CanvasH / 2);
        canvas.StrokeDashPattern = null;
    }

    private static void DrawFallbackBackground(ICanvas canvas)
    {
        // Sand/desert gradient
        canvas.SetFillPaint(new LinearGradientPaint
        {
            StartColor = Color.FromArgb("#F2D8A6"),
            EndColor = Color.FromArgb("#E0BE7E"),
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
        }, new RectF(0, 0, CanvasW, CanvasH));
        canvas.FillRectangle(0, 0, CanvasW, CanvasH);

        // Sand texture: wavy darker bands
        canvas.StrokeColor = Color.FromArgb("#22A07028");
        canvas.StrokeSize = 1.5f;
        for (float y = 6; y < CanvasH; y += 14)
        {
            var path = new PathF();
            path.MoveTo(0, y);
            for (float x = 0; x <= CanvasW; x += 18)
            {
                float yy = y + (float)Math.Sin(x * 0.06f + y * 0.2f) * 2.5f;
                path.LineTo(x, yy);
            }
            canvas.DrawPath(path);
        }

        // Dotted sand grain
        canvas.FillColor = Color.FromArgb("#33A07028");
        var rng = new Random(42); // deterministic so dots don't jitter every frame
        for (int i = 0; i < 80; i++)
        {
            float x = (float)rng.NextDouble() * CanvasW;
            float y = (float)rng.NextDouble() * CanvasH;
            canvas.FillCircle(x, y, 1.2f);
        }

        // Subtle border
        canvas.StrokeColor = Color.FromArgb("#A07028");
        canvas.StrokeSize = 2;
        canvas.DrawRectangle(1, 1, CanvasW - 2, CanvasH - 2);
    }

    private static void DrawDecorations(ICanvas canvas, List<Decoration> decos)
    {
        foreach (var d in decos)
        {
            switch (d.Kind)
            {
                case 0: // bush - green star
                    canvas.FillColor = Color.FromArgb("#3F9D4F");
                    DrawStar(canvas, d.X, d.Y, d.Size, 5);
                    canvas.FillColor = Color.FromArgb("#5BC76A");
                    DrawStar(canvas, d.X, d.Y, d.Size * 0.6f, 5);
                    break;
                case 1: // rock - gray rounded rect
                    canvas.FillColor = Color.FromArgb("#7C7065");
                    canvas.FillRoundedRectangle(d.X - d.Size / 2, d.Y - d.Size / 3, d.Size, d.Size * 0.66f, 3);
                    canvas.FillColor = Color.FromArgb("#998A7B");
                    canvas.FillRoundedRectangle(d.X - d.Size / 2 + 1, d.Y - d.Size / 3 + 1, d.Size - 2, 3, 1);
                    break;
                case 2: // sand patch - darker oval
                    canvas.FillColor = Color.FromArgb("#22A07028");
                    canvas.FillEllipse(d.X - d.Size, d.Y - d.Size / 2, d.Size * 2, d.Size);
                    break;
            }
        }
    }

    private static void DrawStar(ICanvas canvas, float cx, float cy, float r, int points)
    {
        var path = new PathF();
        for (int i = 0; i < points * 2; i++)
        {
            double ang = -Math.PI / 2 + i * Math.PI / points;
            float rad = (i % 2 == 0) ? r : r * 0.5f;
            float x = cx + (float)Math.Cos(ang) * rad;
            float y = cy + (float)Math.Sin(ang) * rad;
            if (i == 0) path.MoveTo(x, y); else path.LineTo(x, y);
        }
        path.Close();
        canvas.FillPath(path);
    }

    private void DrawObstacles(ICanvas canvas, List<Obstacle> obstacles)
    {
        foreach (var o in obstacles)
        {
            // Shadow
            canvas.FillColor = Color.FromArgb("#33000000");
            canvas.FillRoundedRectangle(o.X + 2, o.Y + 3, o.W, o.H, 3);

            var obstacleImage = o.IsHazard ? _barricadeImage : _crateImage;
            if (obstacleImage != null)
            {
                var drawHeight = o.IsHazard ? o.H * 2.2f : o.H * 2.7f;
                var drawWidth = o.IsHazard ? o.W * 1.35f : o.W * 1.15f;
                canvas.DrawImage(
                    obstacleImage,
                    o.X + (o.W - drawWidth) / 2,
                    o.Y + (o.H - drawHeight) / 2,
                    drawWidth,
                    drawHeight);
                continue;
            }

            if (o.IsHazard)
            {
                // Yellow/black hazard stripes
                canvas.FillColor = Color.FromArgb("#1F2937");
                canvas.FillRoundedRectangle(o.X, o.Y, o.W, o.H, 3);
                canvas.SaveState();
                var clipPath = new PathF();
                clipPath.AppendRoundedRectangle(o.X, o.Y, o.W, o.H, 3);
                canvas.ClipPath(clipPath);
                canvas.FillColor = Color.FromArgb("#FBBF24");
                float stripeW = 8;
                for (float x = o.X - o.H; x < o.X + o.W; x += stripeW * 2)
                {
                    var stripe = new PathF();
                    stripe.MoveTo(x, o.Y);
                    stripe.LineTo(x + stripeW, o.Y);
                    stripe.LineTo(x + stripeW + o.H, o.Y + o.H);
                    stripe.LineTo(x + o.H, o.Y + o.H);
                    stripe.Close();
                    canvas.FillPath(stripe);
                }
                canvas.RestoreState();
                // Border
                canvas.StrokeColor = Color.FromArgb("#9CA3AF");
                canvas.StrokeSize = 1.5f;
                canvas.DrawRoundedRectangle(o.X, o.Y, o.W, o.H, 3);
            }
            else
            {
                // Wooden crate
                canvas.FillColor = Color.FromArgb("#A1693E");
                canvas.FillRoundedRectangle(o.X, o.Y, o.W, o.H, 3);
                // Plank highlights
                canvas.StrokeColor = Color.FromArgb("#7A4E2A");
                canvas.StrokeSize = 1.5f;
                int planks = (int)(o.W / 14);
                for (int p = 1; p < planks; p++)
                {
                    float px = o.X + p * (o.W / planks);
                    canvas.DrawLine(px, o.Y, px, o.Y + o.H);
                }
                canvas.DrawLine(o.X, o.Y + o.H / 2, o.X + o.W, o.Y + o.H / 2);
                canvas.StrokeColor = Color.FromArgb("#C68A53");
                canvas.StrokeSize = 1;
                canvas.DrawLine(o.X + 2, o.Y + 2, o.X + o.W - 2, o.Y + 2);
            }
        }
    }

    private static void DrawTank(ICanvas canvas, TankState tank, GraphicsImage? sprite)
    {
        // Ground shadow (drawn before rotation, in world space)
        canvas.FillColor = Color.FromArgb("#33000000");
        canvas.FillEllipse(tank.X - TankSize / 2 - 1, tank.Y + TankSize / 2 - 4, TankSize + 2, 8);

        canvas.SaveState();
        canvas.Translate(tank.X, tank.Y);
        canvas.Rotate(tank.Angle);

        if (sprite != null)
        {
            canvas.DrawImage(sprite, -TankSize * 0.82f, -TankSize * 0.96f, TankSize * 1.64f, TankSize * 1.92f);
            canvas.RestoreState();
            return;
        }

        // Treads
        canvas.FillColor = tank.TreadColor;
        canvas.FillRoundedRectangle(-TankSize / 2 - 4, -TankSize / 2 + 2, 6, TankSize - 4, 2);
        canvas.FillRoundedRectangle(TankSize / 2 - 2, -TankSize / 2 + 2, 6, TankSize - 4, 2);

        // Tread cleats
        canvas.FillColor = Color.FromArgb("#000000");
        for (int i = 0; i < 4; i++)
        {
            float y = -TankSize / 2 + 4 + i * 6;
            canvas.FillRectangle(-TankSize / 2 - 4, y, 6, 2);
            canvas.FillRectangle(TankSize / 2 - 2, y, 6, 2);
        }

        // Body shadow
        canvas.FillColor = Color.FromArgb("#33000000");
        canvas.FillRoundedRectangle(-TankSize / 2 + 1, -TankSize / 2 + 2, TankSize, TankSize, 5);

        // Body
        canvas.FillColor = tank.BodyColor;
        canvas.FillRoundedRectangle(-TankSize / 2, -TankSize / 2, TankSize, TankSize, 5);

        // Top highlight
        canvas.FillColor = Color.FromArgb("#33FFFFFF");
        canvas.FillRoundedRectangle(-TankSize / 2 + 2, -TankSize / 2 + 2, TankSize - 4, 6, 3);

        // Bolts on body corners
        canvas.FillColor = Color.FromArgb("#1F2937");
        float bx = TankSize / 2 - 4, by = TankSize / 2 - 4;
        canvas.FillCircle(-bx, -by, 1.5f);
        canvas.FillCircle(bx, -by, 1.5f);
        canvas.FillCircle(-bx, by, 1.5f);
        canvas.FillCircle(bx, by, 1.5f);

        // Turret base
        canvas.FillColor = Color.FromArgb("#33000000");
        canvas.FillCircle(0.5f, 1.5f, TankSize / 3);
        canvas.FillColor = tank.BodyColor;
        canvas.FillCircle(0, 0, TankSize / 3);
        // Turret rim
        canvas.StrokeColor = Color.FromArgb("#1F2937");
        canvas.StrokeSize = 1.2f;
        canvas.DrawCircle(0, 0, TankSize / 3);
        // Turret highlight
        canvas.FillColor = Color.FromArgb("#44FFFFFF");
        canvas.FillCircle(-2, -2, TankSize / 6);

        // Barrel
        canvas.FillColor = Color.FromArgb("#1F2937");
        canvas.FillRoundedRectangle(-3, -TankSize / 2 - 14, 6, 17, 2);
        canvas.FillColor = Color.FromArgb("#374151");
        canvas.FillRoundedRectangle(-2, -TankSize / 2 - 13, 4, 15, 1.5f);
        // Muzzle
        canvas.FillColor = Color.FromArgb("#0B0F19");
        canvas.FillRectangle(-2, -TankSize / 2 - 14, 4, 2.5f);

        canvas.RestoreState();
    }
}
