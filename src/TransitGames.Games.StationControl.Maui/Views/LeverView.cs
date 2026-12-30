using TransitGames.Games.StationControl.Maui.Effects;
using TransitGames.Games.StationControl.Maui.ViewModels;
using TransitGames.Games.StationControl.Resources;
using TransitGames.UI.Effects;

namespace TransitGames.Games.StationControl.Maui.Views;

/// <summary>
/// Calling a level: the lever of a signal box is pulled over to it, and the stack of chips beside it shows what it would pay.
/// </summary>
public sealed class LeverView : Grid
{
    private readonly LeverDrawable _lever = new();
    private readonly StackDrawable _stack = new();
    private readonly GraphicsView _leverView;
    private readonly GraphicsView _stackView;
    private readonly Label _title = Text(22);
    private readonly Label _level = Text(30);
    private readonly Label _reward = Text(17);
    private LevelRequest? _request;
    private TaskCompletionSource<int?>? _done;

    public LeverView()
    {
        IsVisible = false;
        BackgroundColor = EffectColors.Backdrop;
        _leverView = new GraphicsView { Drawable = _lever, HeightRequest = 230 };
        _leverView.StartInteraction += OnTouched;
        _leverView.DragInteraction += OnTouched;
        _stackView = new GraphicsView { Drawable = _stack, HeightRequest = 230, WidthRequest = 90, InputTransparent = true };
        var picture = new Grid { ColumnDefinitions = [new(), new(GridLength.Auto)] };
        picture.Add(_leverView);
        picture.Add(_stackView, 1);

        var steps = new Grid { ColumnDefinitions = [new(70), new(), new(70)], ColumnSpacing = 10 };
        steps.Add(Choice("−", () => Set(_lever.Level - 1)));
        steps.Add(_level, 1);
        steps.Add(Choice("+", () => Set(_lever.Level + 1)), 2);

        var confirm = Choice(StationControlStrings.LeverConfirm, () => _done?.TrySetResult(_lever.Level));
        confirm.BackgroundColor = EffectColors.Mint;
        var cancel = Choice(StationControlStrings.LeverCancel, () => _done?.TrySetResult(null));
        cancel.BackgroundColor = Colors.Transparent;
        cancel.TextColor = Colors.White;
        Children.Add(new VerticalStackLayout
        {
            Spacing = 12,
            Padding = 28,
            VerticalOptions = LayoutOptions.Center,
            Children = { _title, picture, steps, _reward, confirm, cancel },
        });
    }

    public async Task<int?> PickAsync(LevelRequest request)
    {
        _request = request;
        _done = new TaskCompletionSource<int?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _title.Text = request.Title;
        (_lever.Most, _stack.Most) = (request.MaxLevel, request.MaxLevel * request.ChipsPerLevel);
        Set(Math.Max(1, request.MaxLevel / 3));
        IsVisible = true;
        try
        {
            return await _done.Task;
        }
        finally
        {
            IsVisible = false;
            _done = null;
        }
    }

    private void OnTouched(object? sender, TouchEventArgs e)
    {
        if (e.Touches.Length > 0 && _leverView.Width > 0)
        {
            Set((int)Math.Round(1 + (_lever.Most - 1) * Math.Clamp((e.Touches[0].X / _leverView.Width - 0.12) / 0.76, 0, 1)));
        }
    }

    private void Set(int level)
    {
        if (_request is not { } request)
        {
            return;
        }

        _lever.Level = Math.Clamp(level, 1, request.MaxLevel);
        _stack.Chips = _lever.Level * request.ChipsPerLevel;
        _level.Text = $"{_lever.Level} {request.Unit}";
        _level.FontSize = _level.Text.Length > 16 ? 20 : 28;
        _reward.Text = string.Format(StationControlStrings.LeverRewardFormat, _stack.Chips);
        _leverView.Invalidate();
        _stackView.Invalidate();
    }

    private static Label Text(double size) => new()
    {
        FontSize = size,
        FontAttributes = FontAttributes.Bold,
        TextColor = Colors.White,
        HorizontalTextAlignment = TextAlignment.Center,
        VerticalTextAlignment = TextAlignment.Center,
    };

    private static Button Choice(string text, Action run)
    {
        var button = new Button { Text = text, BackgroundColor = EffectColors.Paper, TextColor = EffectColors.Ink, FontAttributes = FontAttributes.Bold, FontSize = text.Length == 1 ? 24 : 16, CornerRadius = 14, MinimumHeightRequest = 50 };
        button.Clicked += (_, _) => run();
        return button;
    }

    private sealed class LeverDrawable : IDrawable
    {
        public int Level { get; set; } = 1;

        public int Most { get; set; } = 10;

        public void Draw(ICanvas canvas, RectF area)
        {
            var pivot = new PointF(area.Center.X, area.Bottom - 30);
            var length = Math.Min(area.Height - 60, area.Width * 0.52f);
            for (var i = 1; i <= Most; i++)
            {
                var (sin, cos) = MathF.SinCos(Angle(i));
                canvas.StrokeColor = Colors.White.WithAlpha(i <= Level ? 0.9f : 0.3f);
                canvas.StrokeSize = 3;
                canvas.DrawLine(pivot.X + cos * length * 1.02f, pivot.Y + sin * length * 1.02f, pivot.X + cos * length * 1.12f, pivot.Y + sin * length * 1.12f);
            }

            var (s, c) = MathF.SinCos(Angle(Level));
            canvas.StrokeLineCap = LineCap.Round;
            canvas.StrokeColor = Colors.LightGray;
            canvas.StrokeSize = 12;
            canvas.DrawLine(pivot.X, pivot.Y, pivot.X + c * length * 0.8f, pivot.Y + s * length * 0.8f);
            canvas.FillColor = EffectColors.Coral;
            canvas.FillCircle(pivot.X + c * length * 0.86f, pivot.Y + s * length * 0.86f, 19);
            canvas.FillColor = Color.FromArgb("#FF2F4F4F");
            canvas.FillRoundedRectangle(pivot.X - 60, pivot.Y - 12, 120, 40, 8);
        }

        private float Angle(int level) => MathF.PI * (-0.86f + 0.72f * (Most == 1 ? 0.5f : (level - 1f) / (Most - 1)));
    }
}
