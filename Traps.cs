using System;
using System.Collections.Generic;
using System.IO;
using GTA;
using GTA.Math;
using GTA.Native;

// Buy trap houses run by named cooks, collect cash, defend them and raid enemy labs
public class Traps : Script
{
    private class Trap
    {
        public string Name;
        public Vector3 At;
        public int Enemy;        // 0 = can be yours, 1 = Ballas lab, 2 = Vagos lab
        public bool Owned;
        public int Stash, Cooldown;
        public Blip Blip;
    }

    private static readonly string[] Models = { "s_m_y_cop_01", "g_m_y_ballaorig_01", "g_m_y_mexgoon_01" };

    private readonly Trap[] traps =
    {
        New("Big Mo's trap", -130f, -1585f, 33f, 0), New("Keisha's trap", -10f, -1450f, 30f, 0),
        New("Old Man Ray's trap", 60f, -1880f, 22f, 0), New("Ballas lab", 20f, -1880f, 23f, 1),
        New("Vagos lab", 350f, -2010f, 22f, 2)
    };

    public static bool Tip;    // set by Snitches: cops raid one of your houses
    private readonly Random rng = new Random();
    private readonly List<Ped> foes = new List<Ped>();
    private Trap fight, raided;
    private int hold, nextCook, nextRaid = -1, raidEnd, raider;

    public Traps()
    {
        Load();
        foreach (Trap t in traps)
        {
            t.Blip = World.CreateBlip(t.At);
            t.Blip.Scale = 0.8f;
            Paint(t);
        }
        Tick += OnTick;
        Aborted += (s, e) => { foreach (Trap t in traps) t.Blip.Delete(); Clear(); };
        Interval = 500;
    }

    private static Trap New(string name, float x, float y, float z, int enemy)
    {
        return new Trap { Name = name, At = new Vector3(x, y, z), Enemy = enemy };
    }

    private void OnTick(object sender, EventArgs e)
    {
        Ped me = Game.Player.Character;
        if (me == null || !me.Exists() || me.IsDead) return;
        if (nextRaid < 0) nextRaid = Game.GameTime + 360000;
        if (nextCook == 0) nextCook = Game.GameTime + 60000;

        // Cooks add $300 a minute to each of your houses
        if (Game.GameTime >= nextCook)
        {
            nextCook = Game.GameTime + 60000;
            foreach (Trap t in traps)
                if (t.Owned && t != raided) t.Stash = Math.Min(9000, t.Stash + 300);
            Save();
        }

        Raids(me);
        bool standing = false;

        foreach (Trap t in traps)
        {
            float far = me.Position.DistanceTo2D(t.At);

            if (t.Enemy > 0 && far < 40f && fight == null && raided == null && Game.GameTime >= t.Cooldown)
            {
                Spawn(t, t.Enemy, me);
                if (foes.Count > 0) fight = t;
            }

            if (far > 4f || me.IsInVehicle()) continue;
            standing = true;
            Visit(t);
        }
        if (!standing) hold = 0;

        if (fight != null && me.Position.DistanceTo2D(fight.At) > 150f) Clear();
    }

    private void Visit(Trap t)
    {
        bool clear = !foes.Exists(p => p.Exists() && p.IsAlive);

        if (t.Enemy > 0)
        {
            if (fight != t) return;
            if (!clear) { Say("Clear the lab first"); return; }
            if (!Held(5000, "Grabbing the cash")) return;
            t.Cooldown = Game.GameTime + 600000;
            Clear();
            Game.Player.Money += 6000;
            Say("You ran off with $6000");
        }
        else if (!t.Owned)
        {
            if (Game.Player.Money < 5000) { Say(t.Name + " costs $5000"); return; }
            if (!Held(4000, "Buying " + t.Name)) return;
            Game.Player.Money -= 5000;
            t.Owned = true;
            Paint(t);
            Save();
            Say(t.Name + " is open for business");
        }
        else if (t != raided && t.Stash > 0 && Held(2000, "Collecting"))
        {
            Game.Player.Money += t.Stash;
            Say(t.Name + " paid $" + t.Stash);
            t.Stash = 0;
            Save();
        }
    }

    // Rivals or cops hit one of your houses. You have 3 minutes to defend it
    private void Raids(Ped me)
    {
        if (raided == null)
        {
            if (fight != null || (!Tip && Game.GameTime < nextRaid)) return;
            nextRaid = Game.GameTime + rng.Next(360000, 600000);

            var mine = new List<Trap>();
            foreach (Trap t in traps) if (t.Owned) mine.Add(t);
            if (mine.Count == 0) { Tip = false; return; }

            raided = mine[rng.Next(mine.Count)];
            raider = Tip ? 0 : rng.Next(3);
            Tip = false;
            raidEnd = Game.GameTime + 180000;
            raided.Blip.IsFlashing = true;
            Say((raider == 0 ? "Cops" : raider == 1 ? "Ballas" : "Vagos") + " are raiding " + raided.Name + "!");
            return;
        }

        float far = me.Position.DistanceTo2D(raided.At);
        if (foes.Count == 0)
        {
            if (far < 60f) Spawn(raided, raider, me);
            else if (Game.GameTime >= raidEnd) EndRaid(false);
            return;
        }
        if (!foes.Exists(p => p.Exists() && p.IsAlive)) EndRaid(true);
        else if (far > 200f) EndRaid(false);
    }

    private void EndRaid(bool saved)
    {
        if (!saved) raided.Stash = 0;
        Say(saved ? "You saved " + raided.Name : "They cleaned out " + raided.Name);
        raided.Blip.IsFlashing = false;
        raided = null;
        Clear();
        Save();
    }

    private void Spawn(Trap t, int who, Ped me)
    {
        var model = new Model(Models[who]);
        if (!model.Request(2000)) return;
        for (int i = 0; i < 4; i++)
        {
            Ped p = World.CreatePed(model, World.GetNextPositionOnSidewalk(t.At.Around(6f + i * 2f)));
            if (p == null) continue;
            p.Weapons.Give(WeaponHash.Pistol, 90, true, true);
            Function.Call(Hash.TASK_COMBAT_PED, p.Handle, me.Handle, 0, 16);
            foes.Add(p);
        }
        model.MarkAsNoLongerNeeded();
    }

    private void Clear()
    {
        foreach (Ped p in foes) if (p.Exists()) p.MarkAsNoLongerNeeded();
        foes.Clear();
        fight = null;
    }

    private bool Held(int time, string what)
    {
        hold += Interval;
        Say(what + "...");
        if (hold < time) return false;
        hold = 0;
        return true;
    }

    private static void Paint(Trap t)
    {
        t.Blip.Color = t.Enemy > 0 ? BlipColor.Red : t.Owned ? BlipColor.Green : BlipColor.White;
        t.Blip.Name = t.Name;
    }

    private string FilePath() { return Path.Combine(BaseDirectory, "traps.txt"); }

    private void Save()
    {
        var lines = new string[3];
        for (int i = 0; i < 3; i++) lines[i] = traps[i].Owned + "," + traps[i].Stash;
        try { File.WriteAllLines(FilePath(), lines); } catch { }
    }

    private void Load()
    {
        try
        {
            string[] lines = File.ReadAllLines(FilePath());
            for (int i = 0; i < 3; i++)
            {
                string[] d = lines[i].Split(',');
                traps[i].Owned = bool.Parse(d[0]);
                traps[i].Stash = int.Parse(d[1]);
            }
        }
        catch { }
    }

    private static void Say(string text) { GTA.UI.Screen.ShowSubtitle(text, 1500); }
}
