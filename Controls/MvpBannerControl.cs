using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace CSMVP.Controls;

/// <summary>
/// MVP 结算横幅（参照 CS 原版排版）：金属方阵网格从对称线向两侧散开、格子亮度动态切换、
/// 金色小方块从中线飞散；左右两端长距离淡出到透明；左侧头像（右下角叠迷你封面），
/// 右侧描边 MVP 标签 / 放大的玩家 ID / 曲目信息 + 音符。
/// 配色随 <see cref="TeamSide"/> 切换：T = 匪方金色，CT = 警方蓝色。
/// </summary>
public class MvpBannerControl : Control
{
    /// <summary>设计稿宽度，渲染时按实际宽度等比缩放。</summary>
    public const double DesignWidth = 1280;

    /// <summary>设计稿高度。</summary>
    public const double DesignHeight = 216;

    /// <summary>左侧淡出区宽度（设计像素）：从左边缘到此距离由全透明渐变到完全不透明。</summary>
    private const double FadeLeft = 200;

    /// <summary>右侧淡出区宽度：从 DesignWidth-FadeRight 到右边缘渐变到透明。</summary>
    private const double FadeRight = 300;

    /// <summary>内容区左边界（头像左缘），必须位于完全不透明区内。</summary>
    private const double ContentLeft = 230;

    /// <summary>内容区右边界（文字允许到达的最右端）。</summary>
    private const double ContentRight = 980;

    /// <summary>效果对称线（内容中心）：网格波与金色方块由此向两侧散开。</summary>
    private const double MidX = (ContentLeft + ContentRight) / 2;

    private const string DefaultFontFamily = "Microsoft YaHei UI, Segoe UI, sans-serif";

    /// <summary>细体字体：优先用雅黑 UI Light，取不到时回退到常规字重。</summary>
    private const string ThinFontFamily = "Microsoft YaHei UI Light, Microsoft YaHei UI, Segoe UI Light, Segoe UI, sans-serif";

    private static readonly Color TextWhite = Color.Parse("#F7F2E4");

    // ── 阵营配色（由 ApplyPalette 按 TeamSide 赋值）────────────────────────
    private Color _base;
    private Color _mid;
    private Color _cellDim;
    private Color _cellBright;
    private Color _cellHot;
    private Color _accent;
    private Color _textWhite;
    private Color _avatarUnderlay;
    private Color _badgeUnderlay;
    private Color _placeholderA;
    private Color _placeholderB;
    private Color _glow;
    private Color _glass;
    private Color _scratchBright;
    private Color _scratchDark;

    public static readonly StyledProperty<string> PlayerIdProperty =
        AvaloniaProperty.Register<MvpBannerControl, string>(nameof(PlayerId), "Player");

    public static readonly StyledProperty<string> MusicTitleProperty =
        AvaloniaProperty.Register<MvpBannerControl, string>(nameof(MusicTitle), "");

    public static readonly StyledProperty<string> MusicMusicianProperty =
        AvaloniaProperty.Register<MvpBannerControl, string>(nameof(MusicMusician), "");

    public static readonly StyledProperty<Bitmap?> AvatarProperty =
        AvaloniaProperty.Register<MvpBannerControl, Bitmap?>(nameof(Avatar));

    public static readonly StyledProperty<Bitmap?> CoverProperty =
        AvaloniaProperty.Register<MvpBannerControl, Bitmap?>(nameof(Cover));

    /// <summary>阵营："T"=匪方金色，"CT"=警方蓝色。</summary>
    public static readonly StyledProperty<string> TeamSideProperty =
        AvaloniaProperty.Register<MvpBannerControl, string>(nameof(TeamSide), "T");

    /// <summary>网格方块渐变速度（档/秒，0.2 ~ 10）。</summary>
    public static readonly StyledProperty<double> GridSpeedProperty =
        AvaloniaProperty.Register<MvpBannerControl, double>(nameof(GridSpeed), 1.5);

    private readonly DispatcherTimer _animTimer;
    private readonly Stopwatch _animClock = new();

    static MvpBannerControl()
    {
        AffectsRender<MvpBannerControl>(PlayerIdProperty, MusicTitleProperty, MusicMusicianProperty,
            AvatarProperty, CoverProperty, TeamSideProperty);
    }

    public MvpBannerControl()
    {
        // 网格亮度与金色方块需要逐帧变化，20fps 足够顺滑且开销可控。
        _animTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Render,
            (_, _) => InvalidateVisual());
    }

    public string PlayerId
    {
        get => GetValue(PlayerIdProperty);
        set => SetValue(PlayerIdProperty, value);
    }

    public string MusicTitle
    {
        get => GetValue(MusicTitleProperty);
        set => SetValue(MusicTitleProperty, value);
    }

    public string MusicMusician
    {
        get => GetValue(MusicMusicianProperty);
        set => SetValue(MusicMusicianProperty, value);
    }

    public Bitmap? Avatar
    {
        get => GetValue(AvatarProperty);
        set => SetValue(AvatarProperty, value);
    }

    public Bitmap? Cover
    {
        get => GetValue(CoverProperty);
        set => SetValue(CoverProperty, value);
    }

    public string TeamSide
    {
        get => GetValue(TeamSideProperty);
        set => SetValue(TeamSideProperty, value);
    }

    public double GridSpeed
    {
        get => GetValue(GridSpeedProperty);
        set => SetValue(GridSpeedProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _animClock.Restart();
        _animTimer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _animTimer.Stop();
        _animClock.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var width = Bounds.Width > 0 ? Bounds.Width : DesignWidth;
        var scale = width / DesignWidth;
        if (scale <= 0)
        {
            return;
        }

        ApplyPalette();
        var t = _animClock.Elapsed.TotalSeconds;

        using (context.PushTransform(Matrix.CreateScale(scale, scale)))
        {
            var frame = new Rect(0, 0, DesignWidth, DesignHeight);
            using (context.PushClip(new RoundedRect(frame, 10)))
            using (context.PushOpacityMask(BuildEdgeFadeMask(), frame))
            {
                DrawBackground(context, frame);
                DrawMetalGrid(context, t);
                DrawGoldScatter(context, t);
                DrawAvatar(context);
                DrawTexts(context);
                DrawGlassAndWear(context, frame);
            }
        }
    }

    /// <summary>按阵营选择配色。T = 匪方金色（沿用原方案），CT = 警方蓝色（取自参考图 #18415A 蓝底）。</summary>
    private void ApplyPalette()
    {
        if (string.Equals(TeamSide, "CT", StringComparison.OrdinalIgnoreCase))
        {
            _base = Color.Parse("#14384C");
            _mid = Color.Parse("#1F5470");
            _cellDim = Color.Parse("#3E7191");
            _cellBright = Color.Parse("#7FB2D4");
            _cellHot = Color.Parse("#C9E4F6");
            _accent = Color.Parse("#6EC5F0");
            _textWhite = Color.Parse("#F2F7FB");
            _avatarUnderlay = Color.Parse("#071622");
            _badgeUnderlay = Color.Parse("#040D15");
            _placeholderA = Color.Parse("#1D4A66");
            _placeholderB = Color.Parse("#0E2C3F");
            _glow = Color.FromArgb(255, 60, 140, 200);
            _glass = Color.FromArgb(255, 220, 240, 255);
            _scratchBright = Color.FromArgb(255, 225, 242, 255);
            _scratchDark = Color.FromArgb(255, 4, 14, 24);
        }
        else
        {
            _base = Color.Parse("#3A2A0C");
            _mid = Color.Parse("#6E5218");
            _cellDim = Color.Parse("#9A7A2A");
            _cellBright = Color.Parse("#D9AB3C");
            _cellHot = Color.Parse("#FFE07A");
            _accent = Color.Parse("#FFC81E");
            _textWhite = TextWhite;
            _avatarUnderlay = Color.Parse("#1B1206");
            _badgeUnderlay = Color.Parse("#0B0702");
            _placeholderA = Color.Parse("#4A3813");
            _placeholderB = Color.Parse("#241806");
            _glow = Color.FromArgb(255, 170, 122, 34);
            _glass = Color.FromArgb(255, 255, 248, 220);
            _scratchBright = Color.FromArgb(255, 255, 245, 210);
            _scratchDark = Color.FromArgb(255, 20, 12, 2);
        }
    }

    /// <summary>
    /// 左右两端长距离淡出到透明的水平遮罩（参考 CS 原版：横幅两侧没有硬边，向两边渐渐消失）。
    /// </summary>
    private static LinearGradientBrush BuildEdgeFadeMask()
    {
        var left = FadeLeft / DesignWidth;
        var right = 1 - FadeRight / DesignWidth;
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0, 255, 255, 255), 0),
                new GradientStop(Color.FromArgb(128, 255, 255, 255), left * 0.5),
                new GradientStop(Color.FromArgb(255, 255, 255, 255), left),
                new GradientStop(Color.FromArgb(255, 255, 255, 255), right),
                new GradientStop(Color.FromArgb(128, 255, 255, 255), right + (1 - right) * 0.5),
                new GradientStop(Color.FromArgb(0, 255, 255, 255), 1)
            }
        };
    }

    // ── 背景 ────────────────────────────────────────────────────────────────

    private void DrawBackground(DrawingContext context, Rect frame)
    {
        // 底色：中间偏亮，四角稍暗。
        var baseBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(_base, 0),
                new GradientStop(_mid, 0.5),
                new GradientStop(_base, 1)
            }
        };
        context.FillRectangle(baseBrush, frame);

        // 左上角一团光晕，把视觉重心拉到头像与 MVP 标签。
        var glow = new RadialGradientBrush
        {
            Center = new RelativePoint(0.22, 0.42, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.22, 0.42, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.86, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(1.5, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(150, _glow.R, _glow.G, _glow.B), 0),
                new GradientStop(Color.FromArgb(84, _glow.R, _glow.G, _glow.B), 0.42),
                new GradientStop(Color.FromArgb(30, _glow.R, _glow.G, _glow.B), 0.78),
                new GradientStop(Color.FromArgb(0, 0, 0, 0), 1)
            }
        };
        context.FillRectangle(glow, frame);
    }

    /// <summary>
    /// 金属方阵：网格覆盖整幅画面，亮度波从对称线向左右两侧扫出，
    /// 同时每个格子按固定节奏动态切换亮度，形成金属网格流动感。
    /// </summary>
    private void DrawMetalGrid(DrawingContext context, double t)
    {
        const double cell = 13;
        var maxDist = Math.Max(MidX, DesignWidth - MidX);

        // 波前从中线向两侧扫出，约 1.7 秒走完一趟，循环往复。
        var span = maxDist + 70;
        var wave = (t * span / 1.7) % span;

        // 连续相位：速度由设置 GridSpeed（档/秒）控制。
        var speed = Math.Clamp(GridSpeed, 0.2, 10);
        var phase = t * speed;
        var step0 = (int)Math.Floor(phase);
        var frac = phase - step0;
        // smoothstep 让相邻两档之间的过渡平滑（渐变而非硬切）。
        var smooth = frac * frac * (3 - 2 * frac);

        var cols = (int)Math.Ceiling(DesignWidth / cell);
        var rows = (int)Math.Ceiling(DesignHeight / cell);

        for (var gy = 0; gy < rows; gy++)
        {
            for (var gx = 0; gx < cols; gx++)
            {
                var x = gx * cell;
                var y = gy * cell;
                var cx = x + cell / 2;

                // 取相邻两档的亮度，在它们之间平滑插值 → 0..3 连续值。
                var levelA = HashLevel(gx, gy, step0);
                var levelB = HashLevel(gx, gy, step0 + 1);
                var level = levelA + (levelB - levelA) * smooth;

                var d = Math.Abs(cx - MidX);
                var front = Math.Exp(-Math.Pow(d - wave, 2) / (2 * 34 * 34));
                var alpha = 0.10 + level * 0.07 + front * 0.50;
                if (alpha <= 0.03)
                {
                    continue;
                }

                var color = LerpCellColor(level);
                context.FillRectangle(new SolidColorBrush(color, Math.Clamp(alpha, 0, 0.9)),
                    new Rect(x + 1, y + 1, cell - 2, cell - 2));
            }
        }
    }

    /// <summary>按连续亮度档（0..3）在 dim → bright → hot 之间线性插值取色。</summary>
    private Color LerpCellColor(double level)
    {
        if (level <= 1.5)
        {
            return LerpColor(_cellDim, _cellBright, level / 1.5);
        }
        return LerpColor(_cellBright, _cellHot, (level - 1.5) / 1.5);
    }

    /// <summary>两颜色线性插值。</summary>
    private static Color LerpColor(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromArgb(255,
            (byte)(a.R + (b.R - a.R) * t),
            (byte)(a.G + (b.G - a.G) * t),
            (byte)(a.B + (b.B - a.B) * t));
    }

    /// <summary>格子亮度档位 0..3，随时间步进变化（动态切换）。</summary>
    private static int HashLevel(int gx, int gy, int step)
    {
        unchecked
        {
            var h = gx * 374761393 + gy * 668265263 + step * (int)2246822519;
            h = (h ^ (h >> 13)) * 1274126177;
            return (h ^ (h >> 16)) & 3;
        }
    }

    /// <summary>若干小方块从中线附近诞生，向左右两侧散开并淡出。</summary>
    private void DrawGoldScatter(DrawingContext context, double t)
    {
        const int count = 10;
        var maxDist = Math.Max(MidX, DesignWidth - MidX);
        for (var i = 0; i < count; i++)
        {
            var period = 2.6 + (i % 5) * 0.55;
            var p = ((t + i * 0.83) % period) / period;
            if (p <= 0 || p >= 1)
            {
                continue;
            }

            var dir = (i % 2 == 0) ? -1 : 1;
            var size = 7 + (i % 4) * 3;
            var startX = MidX + dir * (6 + (i % 3) * 10);
            var travel = (maxDist + 30) * (1 - Math.Pow(1 - p, 2));
            var x = startX + dir * travel - size / 2;

            var midY = DesignHeight / 2;
            var yOff = (((i * 53) % 9) - 4) * 11;
            var y = midY + yOff * (0.35 + p * 0.8) - size / 2;

            var alpha = Math.Sin(Math.PI * Math.Min(p / 0.9, 1)) * 0.85;
            if (alpha <= 0.03)
            {
                continue;
            }

            context.FillRectangle(new SolidColorBrush(_accent, alpha), new Rect(x, y, size, size));
            context.FillRectangle(new SolidColorBrush(_cellHot, alpha * 0.9),
                new Rect(x + 1.5, y + 1.5, size - 3, size - 3));
        }
    }

    // ── 头像 ────────────────────────────────────────────────────────────────

    private void DrawAvatar(DrawingContext context)
    {
        var avatarRect = new Rect(ContentLeft, 42, 132, 132);
        var rounded = new RoundedRect(avatarRect, 6);

        // 头像底衬，避免没有头像时露出背景。
        context.FillRectangle(new SolidColorBrush(_avatarUnderlay), avatarRect, 6);

        if (Avatar != null)
        {
            using (context.PushClip(rounded))
            {
                DrawImageCover(context, Avatar, avatarRect);
            }
        }
        else
        {
            DrawAvatarPlaceholder(context, avatarRect);
        }

        // 强调色边框
        context.DrawRectangle(new Pen(new SolidColorBrush(_accent, 0.9), 2), avatarRect, 6);

        // 左上角装饰角标
        context.FillRectangle(new SolidColorBrush(_accent), new Rect(ContentLeft, 42, 22, 4));
        context.FillRectangle(new SolidColorBrush(_accent), new Rect(ContentLeft, 42, 4, 22));

        DrawCoverBadge(context);
    }

    private void DrawAvatarPlaceholder(DrawingContext context, Rect rect)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(_placeholderA, 0),
                new GradientStop(_placeholderB, 1)
            }
        };
        context.FillRectangle(brush, rect, 6);

        // 一个极简的人形剪影
        var cx = rect.X + rect.Width / 2;
        var head = new Rect(cx - 20, rect.Y + 38, 40, 40);
        context.DrawEllipse(new SolidColorBrush(_cellBright, 0.85), null, head);
        var body = new Rect(cx - 34, rect.Y + 86, 68, 60);
        context.DrawEllipse(new SolidColorBrush(_cellBright, 0.85), null, body);
    }

    /// <summary>头像右下角叠加的迷你音乐盒封面。</summary>
    private void DrawCoverBadge(DrawingContext context)
    {
        var badge = new Rect(ContentLeft + 90, 132, 48, 48);
        context.FillRectangle(new SolidColorBrush(_badgeUnderlay), badge.Inflate(3), 5);

        if (Cover != null)
        {
            using (context.PushClip(new RoundedRect(badge, 4)))
            {
                DrawImageCover(context, Cover, badge);
            }
        }
        else
        {
            context.FillRectangle(new SolidColorBrush(_cellBright, 0.75), badge, 4);
            DrawSmallNote(context, badge);
        }

        context.DrawRectangle(new Pen(new SolidColorBrush(_accent, 0.85), 1.5), badge, 4);
    }

    private void DrawSmallNote(DrawingContext context, Rect badge)
    {
        // 用几块矩形拼一个八分音符，保持像素风。
        var brush = new SolidColorBrush(_badgeUnderlay, 0.75);
        var cx = badge.X + badge.Width / 2;
        var cy = badge.Y + badge.Height / 2;
        context.FillRectangle(brush, new Rect(cx - 8, cy + 2, 9, 7), 1);
        context.FillRectangle(brush, new Rect(cx - 1, cy - 11, 3, 15), 1);
        context.FillRectangle(brush, new Rect(cx + 2, cy - 11, 7, 3), 1);
    }

    // ── 文字 ────────────────────────────────────────────────────────────────

    private void DrawTexts(DrawingContext context)
    {
        const double column = ContentLeft + 164;
        var contentMax = ContentRight - column;

        // 顶部：细体小号 MVP 标签，参考 CS 原版外套一个描边小方框。
        const string label = "MVP";
        var labelWidth = MeasureSpacedText(label, 30, FontWeight.Light, 10, ThinFontFamily);
        var labelBox = new Rect(column - 12, 24, labelWidth + 24, 48);
        context.FillRectangle(new SolidColorBrush(_accent, 0.10), labelBox, 4);
        context.DrawRectangle(new Pen(new SolidColorBrush(_accent, 0.9), 1.5), labelBox, 4);
        DrawSpacedText(context, label, column, 31, 30, new SolidColorBrush(_accent),
            FontWeight.Light, 10, ThinFontFamily);

        // 中部：放大的玩家 ID
        var id = string.IsNullOrWhiteSpace(PlayerId) ? "Player" : PlayerId;
        var idText = MakeText(id, 46, new SolidColorBrush(_textWhite), FontWeight.Bold);
        idText.MaxTextWidth = contentMax - 20;
        idText.Trimming = TextTrimming.CharacterEllipsis;
        context.DrawText(idText, new Point(column, 86));

        // 底部：曲目信息：Music - Musician ♪
        var title = string.IsNullOrWhiteSpace(MusicTitle) ? "Music" : MusicTitle;
        var musician = string.IsNullOrWhiteSpace(MusicMusician) ? "Musician" : MusicMusician;
        var line = $"{title} - {musician}";

        var infoText = MakeText(line, 18, new SolidColorBrush(_textWhite, 0.88), FontWeight.Normal);
        infoText.MaxTextWidth = contentMax - 70;
        infoText.Trimming = TextTrimming.CharacterEllipsis;
        context.DrawText(infoText, new Point(column, 162));

        // 末尾小音符
        var noteX = column + Math.Min(infoText.Width, contentMax - 70) + 10;
        DrawNote(context, noteX, 160);
    }

    private static double MeasureSpacedText(string text, double size, FontWeight weight, double spacing,
        string? family)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        double total = 0;
        foreach (var ch in text)
        {
            total += MakeText(ch.ToString(), size, Brushes.Transparent, weight, family).Width + spacing;
        }

        return total - spacing;
    }

    private static void DrawSpacedText(DrawingContext context, string text, double x, double y, double size,
        IBrush brush, FontWeight weight, double spacing, string? family = null)
    {
        var cursor = x;
        foreach (var ch in text)
        {
            var ft = MakeText(ch.ToString(), size, brush, weight, family);
            context.DrawText(ft, new Point(cursor, y));
            cursor += ft.Width + spacing;
        }
    }

    private void DrawNote(DrawingContext context, double x, double y)
    {
        var note = MakeText("♪", 17, new SolidColorBrush(_accent), FontWeight.Normal);
        context.DrawText(note, new Point(x, y));
    }

    private static FormattedText MakeText(string text, double size, IBrush brush, FontWeight weight,
        string? family = null)
    {
        return new FormattedText(
            text,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily(family ?? DefaultFontFamily), FontStyle.Normal, weight),
            size,
            brush);
    }

    // ── 玻璃反光与磨损 ───────────────────────────────────────────────────────

    private void DrawGlassAndWear(DrawingContext context, Rect frame)
    {
        // 斜向玻璃反光带
        var glass = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.0, 0.0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.55, 1.0, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(46, _glass.R, _glass.G, _glass.B), 0.0),
                new GradientStop(Color.FromArgb(12, _glass.R, _glass.G, _glass.B), 0.22),
                new GradientStop(Color.FromArgb(0, _glass.R, _glass.G, _glass.B), 0.42)
            }
        };
        context.FillRectangle(glass, frame);

        // 顶部一道细高光
        context.FillRectangle(new SolidColorBrush(Color.FromArgb(56, _glass.R, _glass.G, _glass.B)),
            new Rect(0, 0, DesignWidth, 1.5));

        // 磨损划痕：固定种子，保证稳定不闪烁
        var random = new Random(0x1F3D9B);
        for (var i = 0; i < 22; i++)
        {
            var x1 = random.NextDouble() * DesignWidth;
            var y1 = random.NextDouble() * DesignHeight;
            var len = 20 + random.NextDouble() * 150;
            var slope = (random.NextDouble() - 0.5) * 0.35;
            var bright = random.NextDouble() > 0.55;
            var alpha = (byte)(4 + random.NextDouble() * 12);
            var src = bright ? _scratchBright : _scratchDark;
            var color = Color.FromArgb(alpha, src.R, src.G, src.B);
            var pen = new Pen(new SolidColorBrush(color), 0.8);
            context.DrawLine(pen, new Point(x1, y1), new Point(x1 + len, y1 + len * slope));
        }

        // 四周轻微压暗，强化中心对比
        var vignette = new RadialGradientBrush
        {
            Center = new RelativePoint(0.40, 0.5, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.40, 0.5, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(1.05, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(1.25, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.55),
                new GradientStop(Color.FromArgb(44, 0, 0, 0), 1.0)
            }
        };
        context.FillRectangle(vignette, frame);
    }

    // ── 工具 ────────────────────────────────────────────────────────────────

    /// <summary>等比裁切填充，保持图片不变形。</summary>
    private static void DrawImageCover(DrawingContext context, Bitmap bitmap, Rect dest)
    {
        var srcW = bitmap.PixelSize.Width;
        var srcH = bitmap.PixelSize.Height;
        if (srcW <= 0 || srcH <= 0)
        {
            return;
        }

        var destRatio = dest.Width / dest.Height;
        var srcRatio = (double)srcW / srcH;

        Rect source;
        if (srcRatio > destRatio)
        {
            var w = srcH * destRatio;
            source = new Rect((srcW - w) / 2, 0, w, srcH);
        }
        else
        {
            var h = srcW / destRatio;
            source = new Rect(0, (srcH - h) / 2, srcW, h);
        }

        context.DrawImage(bitmap, source, dest);
    }
}
