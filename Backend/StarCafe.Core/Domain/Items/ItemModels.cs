using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace StarCafe.Core.Domain.Items;

/// <summary>Item definition from res://Data/Items/items.json.</summary>
public sealed class ItemDef
{
	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	/// <summary>"Getraenk", "Zutat", "Waffe", "Werkzeug" or "Beweis".</summary>
	public string Category { get; set; } = "Werkzeug";

	public string Description { get; set; } = "";

	/// <summary>Max stack size (1 = not stackable).</summary>
	public int Stack { get; set; } = 1;

	/// <summary>Placeholder icon colour until there is art.</summary>
	public string Color { get; set; } = "#40c8e0";

	/// <summary>Placeholder icon text (1–2 letters).</summary>
	public string Icon { get; set; } = "?";

	/// <summary>Optional icon image (res://…png).</summary>
	public string Texture { get; set; } = "";

	/// <summary>Value in credits (selling/stealing – placeholder).</summary>
	public int Value { get; set; }

	/// <summary>Weapon damage (0 = not a weapon; fists do 1).</summary>
	public int Damage { get; set; }

	/// <summary>Seconds between swings.</summary>
	public float Cooldown { get; set; } = 0.4f;

	/// <summary>Swing reach in pixels.</summary>
	public float Reach { get; set; } = 48f;

	/// <summary>Knockback strength.</summary>
	public float Knockback { get; set; } = 260f;

	public bool IsWeapon => Damage > 0;
}

public sealed class ItemFile
{
	public List<ItemDef> Items { get; set; } = new List<ItemDef>();
}
