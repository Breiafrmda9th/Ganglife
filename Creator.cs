using System;
using System.Collections.Generic;
using System.IO;
using GTA;
using GTA.Math;
using GTA.Native;

// Make your own character. Stand on the pink dot. RUN = next, JUMP = change
public class Creator : Script
{
    private static readonly string[] Items =
    {
        "Become custom (male)", "Become custom (female)", "Mom's face", "Dad's face", "Hair", "Hair colour",
        "Top", "Arms / gloves", "Undershirt", "Pants", "Shoes", "Mask", "Save character",
        "Load character", "Back to story character", "Close"
    };
    private static readonly Vector3 Spot = new Vector3(-162f, -1612f, 34f);

    private readonly Blip blip;
    private bool open, inSpot, custom;
    private int index, storyModel, mom = 21, dad = 0, hairColour, autoAt, nextHeal;
    private bool autoDone;

    public Creator()
    {
        blip = World.CreateBlip(Spot);
        blip.Color = BlipColor.Pink;
        Tick += OnTick;
        Aborted += (s, e) => blip.Delete();
        Interval = 0;
    }

    private void OnTick(object sender, EventArgs e)
    {
        Ped me = Game.Player.Character;
        if (me == null || !me.Exists()) return;

        if (!autoDone) AutoLoad(me);
        me = Game.Player.Character;

        // Story mode can freeze if a custom character dies, so he goes down just before that
        if (custom && !me.IsDead) Survive(me);
        // Last resort only: something killed him outright
        if (custom && me.IsDead) { Become(storyModel); custom = false; open = false; autoDone = false; autoAt = 0; return; }
        if (me.IsDead) return;

        bool here = !me.IsInVehicle() && me.Position.DistanceTo2D(Spot) < 7f;
        if (here && !inSpot) open = true;
        inSpot = here;
        if (!open) return;

        Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 21, true);
        Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 22, true);
        if (Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 21)) index = (index + 1) % Items.Length;

        Function.Call(Hash.DRAW_RECT, 0.5f, 0.19f, 0.28f, 0.11f, 0, 0, 0, 190);
        Text("RUN = next    JUMP = change", 0.14f, 0.28f);
        Text(Items[index], 0.18f, 0.55f);

        if (Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 22)) Pick(me);
    }

    private void Pick(Ped me)
    {
        string item = Items[index];
        if (item == "Close") { open = false; return; }
        if (item == "Load character") { Load(); return; }
        if (item.StartsWith("Become"))
        {
            if (!custom) storyModel = me.Model.Hash;
            Become(new Model(item.Contains("female") ? "mp_f_freemode_01" : "mp_m_freemode_01").Hash);
            custom = true;
            Blend(Game.Player.Character);
            return;
        }
        if (!custom) { Say("Pick 'Become custom' first"); return; }

        if (item == "Back to story character") { Become(storyModel); custom = false; }
        else if (item == "Mom's face") { mom = mom >= 45 ? 21 : mom + 1; Blend(me); }
        else if (item == "Dad's face") { dad = (dad + 1) % 21; Blend(me); }
        else if (item == "Hair") Next(me, 2);
        else if (item == "Hair colour")
        {
            hairColour = (hairColour + 1) % 30;
            Function.Call((Hash)0x4CFFC65454C93A49, me.Handle, hairColour, hairColour);
        }
        else if (item == "Top") Next(me, 11);
        else if (item == "Arms / gloves") Next(me, 3);
        else if (item == "Undershirt") Next(me, 8);
        else if (item == "Pants") Next(me, 4);
        else if (item == "Shoes") Next(me, 6);
        else if (item == "Mask") Next(me, 1);
        else if (item == "Save character") Save(me);
    }

    private static readonly Vector3[] Hospitals =
    {
        new Vector3(341f, -1397f, 32.5f), new Vector3(298f, -585f, 43.3f), new Vector3(-449f, -340f, 34.5f),
        new Vector3(1839f, 3672f, 34.3f), new Vector3(-247f, 6331f, 32.4f)
    };

    // He has 1100 health and goes down under 900, so a big hit still can't kill him
    private void Survive(Ped me)
    {
        if (me.MaxHealth != 1100)
        {
            me.MaxHealth = 1100;
            me.Health = 1100;
            Function.Call(Hash.SET_PED_SUFFERS_CRITICAL_HITS, me.Handle, false);
        }

        // Heal back slowly
        if (Game.GameTime >= nextHeal && me.Health < 1100 && me.Health >= 900)
        {
            nextHeal = Game.GameTime + 200;
            me.Health = Math.Min(1100, me.Health + 2);
        }
        if (me.Health >= 900) return;

        me.IsInvincible = true;
        open = false;
        GTA.UI.Screen.FadeOut(800);
        Wait(1500);

        Vector3 to = Hospitals[0];
        foreach (Vector3 h in Hospitals)
            if (me.Position.DistanceTo(h) < me.Position.DistanceTo(to)) to = h;

        me.Task.ClearAllImmediately();
        me.Position = to;
        me.Health = 1100;
        me.ClearBloodDamage();
        Game.Player.WantedLevel = 0;
        Wait(1000);
        GTA.UI.Screen.FadeIn(800);
        me.IsInvincible = false;
        Say("You woke up at the hospital");
    }

    // Puts your saved character on once, a few seconds after you get control
    private void AutoLoad(Ped me)
    {
        if (me.IsDead || me.Health < 150 || Game.IsLoading || !Function.Call<bool>(Hash.IS_PLAYER_CONTROL_ON, Game.Player.Handle))
        {
            autoAt = 0;
            return;
        }
        if (autoAt == 0) autoAt = Game.GameTime + 5000;
        if (Game.GameTime < autoAt) return;
        autoDone = true;
        if (!File.Exists(FilePath())) return;

        // Already in the custom body (scripts were reloaded)
        if (me.Model.Hash == Game.GenerateHash("mp_m_freemode_01") || me.Model.Hash == Game.GenerateHash("mp_f_freemode_01"))
        {
            storyModel = Game.GenerateHash("player_one");
            custom = true;
        }
        else
        {
            Wallet.Money += 0;   // remembers whose cash to use
        }
        Load();
    }

    // Swaps the body and hands your guns back
    private void Become(int hash)
    {
        var model = new Model(hash);
        if (!model.Request(3000)) { Say("Model did not load"); return; }

        var guns = new Dictionary<WeaponHash, int>();
        Ped old = Game.Player.Character;
        foreach (WeaponHash w in Enum.GetValues(typeof(WeaponHash)))
            if (w != WeaponHash.Unarmed && Function.Call<bool>(Hash.HAS_PED_GOT_WEAPON, old.Handle, (uint)w, false))
                guns[w] = Function.Call<int>(Hash.GET_AMMO_IN_PED_WEAPON, old.Handle, (uint)w);

        Game.Player.ChangeModel(model);
        Ped me = Game.Player.Character;
        Function.Call(Hash.SET_PED_DEFAULT_COMPONENT_VARIATION, me.Handle);
        foreach (var gun in guns) me.Weapons.Give(gun.Key, gun.Value, false, true);
        model.MarkAsNoLongerNeeded();
    }

    private void Blend(Ped me)
    {
        Function.Call(Hash.SET_PED_HEAD_BLEND_DATA, me.Handle, mom, dad, 0, mom, dad, 0, 0.5f, 0.5f, 0f, false);
    }

    private static void Next(Ped me, int slot)
    {
        int count = Function.Call<int>(Hash.GET_NUMBER_OF_PED_DRAWABLE_VARIATIONS, me.Handle, slot);
        if (count < 2) return;
        int now = Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, me.Handle, slot);
        Function.Call(Hash.SET_PED_COMPONENT_VARIATION, me.Handle, slot, (now + 1) % count, 0, 0);
    }

    private string FilePath() { return Path.Combine(BaseDirectory, "creator-character.txt"); }

    private void Save(Ped me)
    {
        var data = new List<string> { me.Model.Hash.ToString(), mom.ToString(), dad.ToString(), hairColour.ToString() };
        for (int i = 0; i < 12; i++)
            data.Add(Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, me.Handle, i).ToString());
        try { File.WriteAllLines(FilePath(), data.ToArray()); Say("Character saved"); }
        catch { Say("Could not save"); }
    }

    private void Load()
    {
        try
        {
            string[] d = File.ReadAllLines(FilePath());
            if (!custom) storyModel = Game.Player.Character.Model.Hash;
            Become(int.Parse(d[0]));
            custom = true;
            mom = int.Parse(d[1]);
            dad = int.Parse(d[2]);
            hairColour = int.Parse(d[3]);
            Ped me = Game.Player.Character;
            Blend(me);
            for (int i = 0; i < 12; i++)
                Function.Call(Hash.SET_PED_COMPONENT_VARIATION, me.Handle, i, int.Parse(d[i + 4]), 0, 0);
            Function.Call((Hash)0x4CFFC65454C93A49, me.Handle, hairColour, hairColour);
        }
        catch { Say("No saved character yet"); }
    }

    private static void Text(string text, float y, float scale)
    {
        Function.Call(Hash.SET_TEXT_FONT, 4);
        Function.Call(Hash.SET_TEXT_SCALE, scale, scale);
        Function.Call(Hash.SET_TEXT_COLOUR, 255, 255, 255, 255);
        Function.Call(Hash.SET_TEXT_CENTRE, true);
        Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
        Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, text);
        Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, 0.5f, y);
    }

    private static void Say(string text) { GTA.UI.Screen.ShowSubtitle(text, 2000); }
}
