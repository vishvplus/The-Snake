using SkiaSharp;

namespace TheSnake.Rendering;

/// <summary>
/// One look: the table, the board, the snake's paint and the matching colours for buttons and text.
/// Each look is a different material, not only a different colour. Retro 97 is the flat LCD screen.
/// </summary>
public sealed record Look(
    string Name,
    string Table,
    string Grain,
    string Peg,
    string BoardA,
    string BoardB,
    string Paint,
    string PaintAccent,
    string Panel,
    string Surface,
    string Edge,
    string Text,
    string Muted,
    string Accent,
    string AccentEdge,
    string OnAccent,
    float GrainStrength,
    bool Lcd = false)
{
    /// <summary>The recessed strip behind a row of choices, and the raised choice on it.</summary>
    public string Track => ToyBox.Mix(SKColor.Parse(Panel), SKColors.Black, IsLight ? 0.09f : 0.28f).ToString();

    public string Chosen => ToyBox.Mix(SKColor.Parse(Surface), SKColors.White, IsLight ? 0.45f : 0.1f).ToString();

    /// <summary>True when dark status bar icons read better.</summary>
    public bool IsLight => Luminance(SKColor.Parse(Table)) > 0.3;

    public static readonly IReadOnlyList<Look> All =
    [
        new("Toy", "#E7CFA4", "#A8763F", "#9A6436", "#F8EAD0", "#EFDAB4", "#2F9A4C", "#F3C34A",
            Panel: "#EFD9B0", Surface: "#F7E6C2", Edge: "#B78D57", Text: "#35210F", Muted: "#5E4027",
            Accent: "#1F7A3C", AccentEdge: "#14532B", OnAccent: "#FFFFFF", GrainStrength: 1),
        new("Night", "#3B2718", "#1E120A", "#8A5A2F", "#6B4A30", "#614229", "#F2B84B", "#E8674A",
            Panel: "#4D3421", Surface: "#5D402A", Edge: "#23150C", Text: "#FBEBD0", Muted: "#DCC29C",
            Accent: "#F2B84B", AccentEdge: "#A87420", OnAccent: "#35210F", GrainStrength: 1.2f),
        new("Felt", "#5A2E1C", "#33170C", "#D9B27A", "#2C7A5B", "#287253", "#F4EAD6", "#D8402F",
            Panel: "#6B3823", Surface: "#74402A", Edge: "#331A0E", Text: "#FBEFD9", Muted: "#E4C9A8",
            Accent: "#F4EAD6", AccentEdge: "#B79F77", OnAccent: "#3A1B0F", GrainStrength: 1),
        new("Beach", "#8CCBD3", "#5FA9B4", "#FFFFFF", "#F5DFA6", "#EFD592", "#E8593B", "#FFF4DC",
            Panel: "#FBEFD2", Surface: "#FFF7E4", Edge: "#C9A96A", Text: "#173640", Muted: "#27505C",
            Accent: "#B93A20", AccentEdge: "#7C2412", OnAccent: "#FFFFFF", GrainStrength: 0.8f),
        new("Retro 97", "#B9C78F", "#A9B77F", "#25301A", "#B9C78F", "#B9C78F", "#25301A", "#25301A",
            Panel: "#C6D39E", Surface: "#C6D39E", Edge: "#7C8A5A", Text: "#25301A", Muted: "#3B4828",
            Accent: "#25301A", AccentEdge: "#10160A", OnAccent: "#D3DFAE", GrainStrength: 0, Lcd: true),
    ];

    public static Look Toy => All[0];

    public static Look Retro => All[^1];

    public static Look Get(string? name) => All.FirstOrDefault(l => l.Name == name) ?? Toy;

    /// <summary>Snake paints a player can pick. The first one keeps the look's own colours.</summary>
    public static readonly IReadOnlyList<(string Name, string Main, string Accent)> Paints =
    [
        ("Match the look", "", ""),
        ("Leaf", "#2F9A4C", "#F3C34A"),
        ("Cherry", "#D0392B", "#FBE3B4"),
        ("Sky", "#2F7FC1", "#F7D04E"),
        ("Plum", "#7B4397", "#F3A6C0"),
        ("Honey", "#F0A92E", "#7A3F1D"),
        ("Plain wood", "#D9AE74", "#8A5A2F"),
    ];

    public Look WithPaint(int index) =>
        Lcd || index <= 0 || index >= Paints.Count ? this : this with { Paint = Paints[index].Main, PaintAccent = Paints[index].Accent };

    public static double Luminance(SKColor c)
    {
        static double Channel(byte v)
        {
            double x = v / 255.0;
            return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(c.Red) + 0.7152 * Channel(c.Green) + 0.0722 * Channel(c.Blue);
    }

    public static double Contrast(string a, string b)
    {
        double x = Luminance(SKColor.Parse(a)), y = Luminance(SKColor.Parse(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }
}
