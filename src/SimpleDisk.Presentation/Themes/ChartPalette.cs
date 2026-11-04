using SimpleDisk.Core.Enums;
using SkiaSharp;

namespace SimpleDisk.Presentation.Themes;

/// <summary>
/// Centralized SkiaSharp color palette matching SimpleDisk design tokens in DesignTokens.xaml.
/// </summary>
public static class ChartPalette
{
    public static readonly SKColor BackgroundApp = SKColor.Parse("#16181D");
    public static readonly SKColor BackgroundCard = SKColor.Parse("#21252C");
    public static readonly SKColor BorderSubtle = SKColor.Parse("#2E333D");
    public static readonly SKColor TextPrimary = SKColor.Parse("#E8EAED");
    public static readonly SKColor TextSecondary = SKColor.Parse("#9AA0AB");
    public static readonly SKColor AccentPrimary = SKColor.Parse("#3B82F6");
    public static readonly SKColor AccentHover = SKColor.Parse("#5B9BFF");
    public static readonly SKColor StatusSafe = SKColor.Parse("#34D399");
    public static readonly SKColor StatusReview = SKColor.Parse("#FBBF24");
    public static readonly SKColor StatusDanger = SKColor.Parse("#F87171");

    public static SKColor GetCategoryColor(FileCategory category) => category switch
    {
        FileCategory.Video => AccentPrimary,
        FileCategory.Images => AccentHover,
        FileCategory.Documents => StatusSafe,
        FileCategory.Archives => StatusReview,
        FileCategory.Installers => StatusDanger,
        FileCategory.Audio => new SKColor(0x60, 0xA5, 0xFA),
        FileCategory.CodeDev => new SKColor(0x38, 0xBD, 0xF8),
        FileCategory.DatabasesVirtualDisks => new SKColor(0x81, 0x8C, 0xF8),
        _ => TextSecondary
    };
}

