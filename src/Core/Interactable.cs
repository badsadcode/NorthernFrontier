using System.Collections.Generic;
using Godot;

namespace NF;

/// <summary>
/// Anything the player can use with E: containers, doors, beds, stoves, workbenches, notes, ladders, shop counters...
/// Structures create these and tag them with a <see cref="Kind"/>; the game decides what each kind does.
/// Collision layer 8 (bit 4) so the interaction ray finds them; a door also blocks movement on layer 1.
///
/// Kinds (Data keys in brackets):
///   container [id, loot, title]   door [open]       bed [rent: price, settlement]   fire [id] (campfire / fireplace)
///   stove                         workbench         note [lore]                      ladder [top: Vector3]
///   shop [settlement, service]    board [settlement] radio [poi]                     generator [prop]
///   water (drink/fill)            sign [text]       property [id] (buy/claim)        trophywall [prop]
///   vehicle [id]                  carcass [id]      camp [id]                        gather [item, count]
/// </summary>
public partial class Interactable : StaticBody3D
{
    public string Kind = "";
    public string Prompt = "";
    public Dictionary<string, Variant> Data = new();
    public const uint Layer = 8;

    public Interactable() { CollisionLayer = Layer; CollisionMask = 0; }

    public static Interactable Make(string kind, string prompt, Vector3 size, Vector3 pos, bool solid = false)
    {
        var it = new Interactable { Kind = kind, Prompt = prompt, Position = pos, Name = "I_" + kind };
        if (solid) it.CollisionLayer = Layer | 1;
        it.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        return it;
    }
    public string Str(string k, string d = "") => Data.TryGetValue(k, out var v) ? v.AsString() : d;
    public int Int(string k, int d = 0) => Data.TryGetValue(k, out var v) ? v.AsInt32() : d;
}
