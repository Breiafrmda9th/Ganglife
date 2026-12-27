using System;
using System.Collections.Generic;
using System.IO;
using GTA;
using GTA.Math;
using GTA.Native;

// Your crib: a stash cops can't touch, rest, and block hangouts. RUN = next, JUMP = pick
public class SafeHouse : Script
{
    private static readonly Vector3 Crib = new Vector3(-14f, -1442f, 31f);
    private static readonly string[] Items =
    {
        "Stash $400", "Take $400", "Stash this gun", "Take my guns", "Rest up",
        "Smoke one", "Call the homies over", "Start a street brawl", "Close"
    };

    private readonly Random rng = new Random();
    private readonly List<Ped> company = new List<Ped>();
    private readonly Dictionary<uint, int> guns = new Dictionary<uint, int>();
    private readonly Blip blip;
    private int money, index;
    private bool open, inSpot;

    public SafeHouse()
    {
        Load();
        blip = World.CreateBlip(Crib);
        blip.Color = BlipColor.Green;
        blip.Scale = 1.1f;
        blip.Name = "The crib";
        Tick += OnTick;
        Aborted += (s, e) => { blip.Delete(); Leave(); };
        Interval = 0;
    }

    private void OnTick(object sender, EventArgs e)
    {
        Ped me = Game.Player.Character;
        if (me == null || !me.Exists() || me.IsDead) { open = false; return; }

        float far = me.Position.DistanceTo2D(Crib);
        if (far > 80f && company.Count > 0) Leave();

        bool here = !me.IsInVehicle() && far < 4f;
        if (here && !inSpot) open = true;
        if (!here) open = false;
        inSpot = here;
        if (!open) return;

        Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 21, true);
        Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 22, true);
        if (Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 21)) index = (index + 1) % Items.Length;

        Function.Call(Hash.DRAW_RECT, 0.5f, 0.2f, 0.28f, 0.14f, 0, 0, 0, 190);
        Text("RUN = next    JUMP = pick", 0.14f, 0.28f);
        Text(Items[index], 0.175f, 0.55f);
        Text("Stash: $" + money + "   Guns: " + guns.Count, 0.23f, 0.3f);

        if (Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 22)) Pick(me);
    }

    private void Pick(Ped me)
    {
        string item = Items[index];
        if (item == "Stash $400")
        {
            if (Game.Player.Money < 400) { Say("You short"); return; }
            Game.Player.Money -= 400;
            money += 400;
            Save();
        }
        else if (item == "Take $400")
        {
            if (money < 400) { Say("Stash is low"); return; }
            money -= 400;
            Game.Player.Money += 400;
            Save();
        }
        else if (item == "Stash this gun")
        {
            WeaponHash gun = me.Weapons.Current.Hash;
            if (gun == WeaponHash.Unarmed) { Say("Hold the gun you want to stash"); return; }
            int ammo = Function.Call<int>(Hash.GET_AMMO_IN_PED_WEAPON, me.Handle, (uint)gun);
            int have;
            guns.TryGetValue((uint)gun, out have);
            guns[(uint)gun] = have + Math.Max(0, ammo);
            Function.Call(Hash.REMOVE_WEAPON_FROM_PED, me.Handle, (uint)gun);
            Save();
            Say("Gun stashed");
        }
        else if (item == "Take my guns")
        {
            foreach (var gun in guns) me.Weapons.Give((WeaponHash)gun.Key, gun.Value, false, true);
            guns.Clear();
            Save();
            Say("You strapped again");
        }
        else if (item == "Rest up")
        {
            GTA.UI.Screen.FadeOut(800);
            Wait(1500);
            me.Health = me.MaxHealth;
            Function.Call(Hash.CLEAR_PED_BLOOD_DAMAGE, me.Handle);
            Function.Call(Hash.ADD_TO_CLOCK_TIME, 6, 0, 0);
            GTA.UI.Screen.FadeIn(800);
        }
        else if (item == "Smoke one")
        {
            open = false;
            Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE, me.Handle, "WORLD_HUMAN_SMOKING", 0, true);
        }
        else if (item == "Call the homies over") Invite();
        else if (item == "Start a street brawl") Brawl();
        else open = false;
    }

    private void Invite()
    {
        if (company.Count > 0) { Say("They already here"); return; }
        string[] acts = { "WORLD_HUMAN_SMOKING", "WORLD_HUMAN_DRINKING", "WORLD_HUMAN_HANG_OUT_STREET" };
        for (int i = 0; i < 3; i++)
        {
            Ped p = Spawn(i);
            if (p != null) Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE, p.Handle, acts[i], 0, true);
        }
        Say("The homies pulled up");
    }

    // Two of the company square up with fists
    private void Brawl()
    {
        company.RemoveAll(p => !p.Exists() || p.IsDead);
        if (company.Count < 2) { Say("Call the homies over first"); return; }
        int a = rng.Next(company.Count);
        int b = (a + 1) % company.Count;
        company[a].Task.ClearAll();
        company[b].Task.ClearAll();
        Function.Call(Hash.TASK_COMBAT_PED, company[a].Handle, company[b].Handle, 0, 16);
        Function.Call(Hash.TASK_COMBAT_PED, company[b].Handle, company[a].Handle, 0, 16);
        open = false;
        Say("Run them hands!");
    }

    private Ped Spawn(int i)
    {
        var model = new Model("g_m_y_famca_01");
        if (!model.Request(2000)) return null;
        Vector3 at = World.GetNextPositionOnSidewalk(Crib.Around(5f + i * 1.5f));
        Ped p = World.CreatePed(model, at);
        model.MarkAsNoLongerNeeded();
        if (p != null) company.Add(p);
        return p;
    }

    private void Leave()
    {
        foreach (Ped p in company) if (p.Exists()) p.MarkAsNoLongerNeeded();
        company.Clear();
    }

    private string FilePath() { return Path.Combine(BaseDirectory, "safehouse.txt"); }

    // First line is the cash, then one gun per line
    private void Save()
    {
        var lines = new List<string> { money.ToString() };
        foreach (var gun in guns) lines.Add(gun.Key + "," + gun.Value);
        try { File.WriteAllLines(FilePath(), lines.ToArray()); } catch { }
    }

    private void Load()
    {
        try
        {
            string[] lines = File.ReadAllLines(FilePath());
            money = int.Parse(lines[0]);
            for (int i = 1; i < lines.Length; i++)
            {
                string[] d = lines[i].Split(',');
                guns[uint.Parse(d[0])] = int.Parse(d[1]);
            }
        }
        catch { }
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
