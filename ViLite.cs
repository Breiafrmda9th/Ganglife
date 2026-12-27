using System;
using System.Collections.Generic;
using GTA;
using GTA.Native;

public class ViLite : Script
{
    // Set to false to get the normal game weapon wheel back
    private static readonly bool CustomWheel = true;

    private readonly Random rng = new Random();
    private bool wheelOpen;
    private int selected;
    private int nextNpcTime;

    private static readonly string[] Scenarios =
    {
        "WORLD_HUMAN_STAND_MOBILE",
        "WORLD_HUMAN_SMOKING",
        "WORLD_HUMAN_DRINKING",
        "WORLD_HUMAN_HANG_OUT_STREET",
        "WORLD_HUMAN_TOURIST_MOBILE"
    };

    public ViLite()
    {
        Tick += OnTick;
        Interval = 0;
    }

    private void OnTick(object sender, EventArgs e)
    {
        Ped me = Game.Player.Character;
        if (me == null || !me.Exists() || me.IsDead) { wheelOpen = false; return; }

        // Hide the default weapon icon, ammo text and crosshair
        Function.Call(Hash.HIDE_HUD_COMPONENT_THIS_FRAME, 2);
        Function.Call(Hash.HIDE_HUD_COMPONENT_THIS_FRAME, 14);
        Function.Call(Hash.HIDE_HUD_COMPONENT_THIS_FRAME, 20);

        DrawBars(me);
        DrawAmmo(me);
        DrawCrosshair(me);
        if (CustomWheel) Wheel(me);
        LivenStreet(me);
    }

    private void DrawBars(Ped me)
    {
        float max = Math.Max(1, me.MaxHealth - 100);
        float health = me.MaxHealth == 1100 ? Clamp((me.Health - 900) / 200f) : Clamp((me.Health - 100) / max);
        float armour = Clamp(me.Armor / 100f);

        Bar(0.05f, health, 80, 220, 120);
        Bar(0.072f, armour, 80, 170, 255);
    }

    private void Bar(float y, float amount, int r, int g, int b)
    {
        const float left = 0.02f, width = 0.13f, height = 0.012f;
        Rect(left + width / 2, y, width, height, 0, 0, 0, 150);
        Rect(left + width * amount / 2, y, width * amount, height, r, g, b, 230);
    }

    private void DrawAmmo(Ped me)
    {
        Weapon w = me.Weapons.Current;
        if (w == null || w.Hash == WeaponHash.Unarmed || w.AmmoInClip < 0) return;

        int reserve = Math.Max(0, w.Ammo - w.AmmoInClip);
        Text(w.AmmoInClip + " / " + reserve, 0.93f, 0.1f, 0.5f, 255);
    }

    // Three lines for pistols, dot in a ring for bigger guns
    private void DrawCrosshair(Ped me)
    {
        WeaponHash gun = me.Weapons.Current.Hash;
        if (gun == WeaponHash.Unarmed) return;
        if (!Function.Call<bool>(Hash.IS_PLAYER_FREE_AIMING, Game.Player.Handle)) return;

        const float aspect = 2.16f; // this phone's width divided by height

        if (SlotFor(gun) == 0)
        {
            Rect(0.5f - 0.0065f, 0.5f, 0.006f, 0.0026f, 255, 255, 255, 235);
            Rect(0.5f + 0.0065f, 0.5f, 0.006f, 0.0026f, 255, 255, 255, 235);
            Rect(0.5f, 0.5f + 0.014f, 0.0012f, 0.013f, 255, 255, 255, 235);
            return;
        }

        Rect(0.5f, 0.5f, 0.0032f, 0.007f, 255, 255, 255, 255);
        for (int i = 0; i < 48; i++)
        {
            double a = Math.PI * 2 * i / 48;
            Rect(0.5f + (float)Math.Cos(a) * 0.035f / aspect,
                 0.5f + (float)Math.Sin(a) * 0.035f,
                 0.0011f, 0.0024f, 255, 255, 255, 200);
        }
    }

    // Slots clockwise from the top
    private static readonly string[] Labels =
        { "PISTOL", "SMG", "FISTS", "HEAVY", "THROWN", "SHOTGUN", "SNIPER", "RIFLE" };
    private readonly List<WeaponHash>[] slots = new List<WeaponHash>[8];
    private readonly int[] pick = new int[8];

    // Hold the weapon button, drag to a box, tap fire to change gun, let go
    private void Wheel(Ped me)
    {
        const int SelectWeapon = 37, LookX = 1, LookY = 2, Attack = 24;
        Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, SelectWeapon, true);
        bool held = Function.Call<bool>(Hash.IS_DISABLED_CONTROL_PRESSED, 0, SelectWeapon);

        if (held && !wheelOpen)
        {
            LoadWeapons(me);
            wheelOpen = true;
        }

        if (!wheelOpen) return;

        if (!held)
        {
            if (slots[selected].Count > 0) me.Weapons.Select(slots[selected][pick[selected]]);
            wheelOpen = false;
            return;
        }

        foreach (int control in new[] { LookX, LookY, Attack, 257, 140 })
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, control, true);

        float x = Function.Call<float>(Hash.GET_DISABLED_CONTROL_NORMAL, 0, LookX);
        float y = Function.Call<float>(Hash.GET_DISABLED_CONTROL_NORMAL, 0, LookY);

        if (x * x + y * y > 0.04f)
        {
            double angle = Math.Atan2(x, -y);
            if (angle < 0) angle += Math.PI * 2;
            selected = (int)Math.Round(angle / (Math.PI / 4)) % 8;
        }

        if (slots[selected].Count > 1 &&
            Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, Attack))
            pick[selected] = (pick[selected] + 1) % slots[selected].Count;

        for (int i = 0; i < 8; i++) DrawSlot(me, i);

        string name = slots[selected].Count > 0
            ? slots[selected][pick[selected]].ToString().ToUpper()
            : "EMPTY";
        Text(name, 0.5f, 0.47f, 0.5f, 255);
        if (slots[selected].Count > 1)
            Text((pick[selected] + 1) + " of " + slots[selected].Count + "  -  tap fire", 0.5f, 0.51f, 0.26f, 200);
    }

    private void DrawSlot(Ped me, int i)
    {
        double a = Math.PI / 4 * i;
        float x = 0.5f + (float)Math.Sin(a) * 0.135f;
        float y = 0.5f - (float)Math.Cos(a) * 0.27f;
        bool on = i == selected;
        bool empty = slots[i].Count == 0;

        if (on) Rect(x, y, 0.069f, 0.099f, 255, 255, 255, 230);
        Rect(x, y, 0.065f, 0.09f, 90, 90, 95, empty ? 80 : 180);
        Rect(x, y + 0.033f, 0.065f, 0.024f, 20, 25, 30, 220);
        Rect(x, y + 0.018f, 0.065f, 0.006f, 70, 210, 200, on ? 255 : 120);

        Text(Labels[i], x, y - 0.026f, 0.3f, empty ? 110 : 255);
        if (empty) return;

        WeaponHash gun = slots[i][pick[i]];
        int ammo = Function.Call<int>(Hash.GET_AMMO_IN_PED_WEAPON, me.Handle, (uint)gun);
        if (i != 2 && ammo >= 0) Text(ammo.ToString(), x, y + 0.022f, 0.26f, 255);
    }

    private void LoadWeapons(Ped me)
    {
        for (int i = 0; i < 8; i++) slots[i] = new List<WeaponHash>();
        slots[2].Add(WeaponHash.Unarmed);
        WeaponHash current = me.Weapons.Current.Hash;

        foreach (WeaponHash hash in Enum.GetValues(typeof(WeaponHash)))
        {
            if (hash == WeaponHash.Unarmed) continue;
            if (!Function.Call<bool>(Hash.HAS_PED_GOT_WEAPON, me.Handle, (uint)hash, false)) continue;

            int slot = SlotFor(hash);
            if (!slots[slot].Contains(hash)) slots[slot].Add(hash);
        }

        for (int i = 0; i < 8; i++)
        {
            int found = slots[i].IndexOf(current);
            if (found >= 0) { pick[i] = found; selected = i; }
            else if (pick[i] >= slots[i].Count) pick[i] = 0;
        }
    }

    private static int SlotFor(WeaponHash hash)
    {
        uint group = Function.Call<uint>(Hash.GET_WEAPONTYPE_GROUP, (uint)hash);
        if (Is(group, "GROUP_PISTOL") || Is(group, "GROUP_STUNGUN")) return 0;
        if (Is(group, "GROUP_SMG") || Is(group, "GROUP_MG")) return 1;
        if (Is(group, "GROUP_HEAVY")) return 3;
        if (Is(group, "GROUP_THROWN") || Is(group, "GROUP_PETROLCAN")) return 4;
        if (Is(group, "GROUP_SHOTGUN")) return 5;
        if (Is(group, "GROUP_SNIPER")) return 6;
        if (Is(group, "GROUP_RIFLE")) return 7;
        return 2;
    }

    private static bool Is(uint group, string name)
    {
        return group == Function.Call<uint>(Hash.GET_HASH_KEY, name);
    }

    // Every 20 seconds, give one calm pedestrian something to do
    private void LivenStreet(Ped me)
    {
        if (Game.GameTime < nextNpcTime) return;
        nextNpcTime = Game.GameTime + 20000;

        foreach (Ped p in World.GetNearbyPeds(me, 40f))
        {
            if (!p.Exists() || p.IsDead || !p.IsHuman || p.IsInVehicle() || p.IsInCombat) continue;
            if (Function.Call<bool>(Hash.IS_ENTITY_A_MISSION_ENTITY, p.Handle)) continue;

            string scenario = Scenarios[rng.Next(Scenarios.Length)];
            Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE, p.Handle, scenario, 0, true);
            break;
        }
    }

    private static float Clamp(float v)
    {
        return Math.Max(0f, Math.Min(1f, v));
    }

    private static void Rect(float x, float y, float w, float h, int r, int g, int b, int a)
    {
        Function.Call(Hash.DRAW_RECT, x, y, w, h, r, g, b, a);
    }

    private static void Text(string text, float x, float y, float scale, int alpha)
    {
        Function.Call(Hash.SET_TEXT_FONT, 4);
        Function.Call(Hash.SET_TEXT_SCALE, scale, scale);
        Function.Call(Hash.SET_TEXT_COLOUR, 255, 255, 255, alpha);
        Function.Call(Hash.SET_TEXT_CENTRE, true);
        Function.Call(Hash.SET_TEXT_OUTLINE);
        Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
        Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, text);
        Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, x, y);
    }
}
