using System;
using System.Collections.Generic;
using GTA;
using GTA.Native;

public class ViLite : Script
{
    // Set to false to get the normal game weapon wheel back
    private static readonly bool CustomWheel = true;

    private readonly Random rng = new Random();
    private readonly List<WeaponHash> owned = new List<WeaponHash>();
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
        float health = Clamp((me.Health - 100) / max);
        float armour = Clamp(me.Armor / 100f);

        Bar(0.93f, health, 80, 220, 120);
        Bar(0.95f, armour, 80, 170, 255);
    }

    private void Bar(float y, float amount, int r, int g, int b)
    {
        const float left = 0.80f, width = 0.16f, height = 0.012f;
        Rect(left + width / 2, y, width, height, 0, 0, 0, 150);
        Rect(left + width * amount / 2, y, width * amount, height, r, g, b, 230);
    }

    private void DrawAmmo(Ped me)
    {
        Weapon w = me.Weapons.Current;
        if (w == null || w.Hash == WeaponHash.Unarmed || w.AmmoInClip < 0) return;

        int reserve = Math.Max(0, w.Ammo - w.AmmoInClip);
        Text(w.AmmoInClip + " / " + reserve, 0.88f, 0.87f, 0.5f, 255);
    }

    private void DrawCrosshair(Ped me)
    {
        if (me.Weapons.Current.Hash == WeaponHash.Unarmed) return;
        if (!Function.Call<bool>(Hash.IS_PLAYER_FREE_AIMING, Game.Player.Handle)) return;

        Rect(0.5f, 0.5f, 0.0025f, 0.0045f, 255, 255, 255, 230);
    }

    // Hold the weapon wheel button, drag to choose, let go to equip
    private void Wheel(Ped me)
    {
        const int SelectWeapon = 37, LookX = 1, LookY = 2;
        Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, SelectWeapon, true);
        bool held = Function.Call<bool>(Hash.IS_DISABLED_CONTROL_PRESSED, 0, SelectWeapon);

        if (held && !wheelOpen)
        {
            LoadWeapons(me);
            selected = Math.Max(0, owned.IndexOf(me.Weapons.Current.Hash));
            wheelOpen = true;
        }

        if (!wheelOpen) return;

        if (!held)
        {
            if (selected < owned.Count) me.Weapons.Select(owned[selected]);
            wheelOpen = false;
            return;
        }

        Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, LookX, true);
        Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, LookY, true);
        float x = Function.Call<float>(Hash.GET_DISABLED_CONTROL_NORMAL, 0, LookX);
        float y = Function.Call<float>(Hash.GET_DISABLED_CONTROL_NORMAL, 0, LookY);

        int count = owned.Count;
        if (count == 0) return;

        if (x * x + y * y > 0.04f)
        {
            double angle = Math.Atan2(x, -y);
            if (angle < 0) angle += Math.PI * 2;
            selected = (int)Math.Round(angle / (Math.PI * 2) * count) % count;
        }

        Rect(0.5f, 0.5f, 1f, 1f, 0, 0, 0, 110);

        for (int i = 0; i < count; i++)
        {
            double a = Math.PI * 2 * i / count;
            float px = 0.5f + (float)Math.Sin(a) * 0.22f;
            float py = 0.5f - (float)Math.Cos(a) * 0.38f;
            bool on = i == selected;

            Rect(px, py, 0.085f, 0.04f, on ? 255 : 20, on ? 80 : 20, on ? 160 : 20, 200);
            Text(owned[i].ToString(), px, py - 0.015f, 0.26f, 255);
        }

        Text(owned[selected].ToString(), 0.5f, 0.48f, 0.55f, 255);
    }

    private void LoadWeapons(Ped me)
    {
        owned.Clear();
        owned.Add(WeaponHash.Unarmed);

        foreach (WeaponHash hash in Enum.GetValues(typeof(WeaponHash)))
        {
            if (hash == WeaponHash.Unarmed || owned.Contains(hash)) continue;
            if (Function.Call<bool>(Hash.HAS_PED_GOT_WEAPON, me.Handle, (uint)hash, false))
                owned.Add(hash);
        }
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
