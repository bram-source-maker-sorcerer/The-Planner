using Godot;

namespace ThePlanner;

/// <summary>
/// The 1979 San Corvo palette: burnt orange, mustard, teal and cream (vision section 4).
/// All placeholder art is drawn in code from these colours so the final mood is visible from day one (D2).
/// </summary>
public static class Palette
{
    public static readonly Color Cream = new("f3e9d2");
    public static readonly Color BurntOrange = new("c8552d");
    public static readonly Color Mustard = new("e0a234");
    public static readonly Color Teal = new("1f4e5a");
    public static readonly Color TealLight = new("3f8f8c");
    public static readonly Color Ink = new("2b2420");
    public static readonly Color Wood = new("5a3b28");
    public static readonly Color WoodLight = new("7d5638");

    public static readonly Color Ground = new("33503f");
    public static readonly Color GroundDark = new("2b4536");
    public static readonly Color Water = new("173d4a");
    public static readonly Color WaterLight = new("2b6170");
    public static readonly Color Jetty = new("8a6a48");
    public static readonly Color Asphalt = new("5e5a54");

    public static readonly Color Blueprint = new("1d4a5c");
    public static readonly Color BlueprintLine = new(0.95f, 0.91f, 0.82f, 0.9f);
    public static readonly Color BlueprintGrid = new(0.95f, 0.91f, 0.82f, 0.12f);

    public static readonly Color Panel = new(0.13f, 0.11f, 0.10f, 0.92f);
    public static readonly Color PanelBorder = new(0.88f, 0.64f, 0.2f, 0.55f);

    public static Color FloorFor(string? room) => room switch
    {
        "Ballroom" => new Color("d8b98a"),
        "Bar" => new Color("b98d5f"),
        "Commodore's office" => new Color("8e3f2c"),
        "Service corridor" => new Color("e3d3ae"),
        "Kitchen" => new Color("e9dfc8"),
        "Staff room" => new Color("cdbb95"),
        "Storeroom" => new Color("b5a07c"),
        "Terrace" => new Color("b9a98c"),
        "Service yard" => Asphalt,
        _ => new Color("d8c8a6"),
    };

    public static Color CrewColor(string? name) => name switch
    {
        "Rosa" => BurntOrange,
        "Dutch" => Mustard,
        "Teddy" => TealLight,
        "Lou" => new Color("e8d6b0"),
        _ => new Color(0.6f, 0.58f, 0.55f),
    };

    public static readonly Color Good = new("7fb58a");
    public static readonly Color Bad = new("e0663a");

    /// <summary>Distinct colours for the four crew members; everyone else is muted.</summary>
    public static Color AgentColor(Planner.Sim.Agents.Agent a) => a.Role switch
    {
        Planner.Sim.Agents.AgentRole.Crew => a.Name switch
        {
            "Rosa" => BurntOrange,
            "Dutch" => Mustard,
            "Teddy" => TealLight,
            "Lou" => new Color("e8d6b0"),
            _ => Cream,
        },
        Planner.Sim.Agents.AgentRole.Guard => new Color("26324a"),
        Planner.Sim.Agents.AgentRole.Staff => new Color("f4f1ea"),
        _ => new Color("8a7a9a"),
    };
}
