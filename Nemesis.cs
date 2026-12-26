using System;
using System.Globalization;
using System.IO;
using GTA;
using GTA.Math;
using GTA.Native;

// Named rivals with ranks and personalities who remember you
public class Nemesis : Script
{
    private class Rival
    {
        public string Name, Trait;
        public int Gang, Rank, Grudge;   // Rank 3 is the leader
        public bool Dead;
    }

    private static readonly string[] Gangs = { "Ballas", "Vagos" };
    private static readonly string[] Models = { "g_m_y_ballaorig_01", "g_m_y_mexgoon_01" };
    private static readonly string[] Ranks = { "Runner", "Soldier", "Shot caller", "Leader" };
    private static readonly Vector3[] Hoods = { new Vector3(100f, -1940f, 21f), new Vector3(330f, -2050f, 21f) };

    private readonly Rival[] rivals =
    {
        New("Tay Loc", 0, 3, "hothead"), New("Lil Smoke", 0, 1, "coward"), New("Dre Bone", 0, 2, "calm"),
        New("Chuy", 1, 3, "calm"), New("Flaco", 1, 2, "hothead"), New("Sleepy", 1, 1, "coward")
    };

    private readonly Random rng = new Random();
    private Rival who;
    private Ped ped;
    private Blip blip;
    private bool hurtByYou, angry;
    private int nextSpawn;

    public Nemesis()
    {
        Load();
        Tick += OnTick;
        Aborted += (s, e) => Release();
        Interval = 0;
    }

    private static Rival New(string name, int gang, int rank, string trait)
    {
        return new Rival { Name = name, Gang = gang, Rank = rank, Trait = trait };
    }

    private void OnTick(object sender, EventArgs e)
    {
        Ped me = Game.Player.Character;
        if (me == null || !me.Exists()) return;

        if (ped == null)
        {
            if (!me.IsDead && Game.GameTime >= nextSpawn) Spawn(me);
            return;
        }
        if (!ped.Exists()) { Release(); return; }

        Tag();
        if (Function.Call<bool>(Hash.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY, ped.Handle, me.Handle, true))
        {
            hurtByYou = true;
            if (!angry) Attack(me);
        }

        if (ped.IsDead) { Killed(); return; }
        if (me.IsDead) { who.Grudge++; Promote(who.Name + " got you. He's moving up"); return; }

        float far = ped.Position.DistanceTo(me.Position);

        // Talks first. Shoots if you aim, get too close to a hothead, or there is history
        if (!angry && far < 25f &&
            (Function.Call<bool>(Hash.IS_PLAYER_FREE_AIMING, Game.Player.Handle) || who.Grudge > 0 ||
             (who.Trait == "hothead" && far < 10f)))
            Attack(me);

        if (angry && who.Trait == "coward" && ped.Health < 150)
            Function.Call(Hash.TASK_SMART_FLEE_PED, ped.Handle, me.Handle, 200f, -1, false, false);

        if (far > 150f)
        {
            if (hurtByYou) { who.Grudge++; Promote(who.Name + " survived. He won't forget you"); }
            else Release();
        }
    }

    // Grudge holders come looking anywhere. Others stay in their own hood
    private void Spawn(Ped me)
    {
        nextSpawn = Game.GameTime + 15000;
        Rival pick = null;
        Vector3 at = Vector3.Zero;

        foreach (Rival r in rivals)
        {
            if (r.Dead) continue;
            bool inHood = me.Position.DistanceTo2D(Hoods[r.Gang]) < 120f;
            bool hunting = r.Grudge > 0 && rng.Next(12) == 0;
            if (!inHood && !hunting) continue;
            if (pick != null && rng.Next(2) == 0) continue;
            pick = r;
            at = World.GetNextPositionOnSidewalk(me.Position.Around(35f));
        }
        if (pick == null) return;

        var model = new Model(Models[pick.Gang]);
        if (!model.Request(1500)) return;
        ped = World.CreatePed(model, at);
        model.MarkAsNoLongerNeeded();
        if (ped == null) return;

        who = pick;
        hurtByYou = angry = false;
        ped.Health = 200 + who.Rank * 40;
        ped.Weapons.Give(who.Rank >= 2 ? WeaponHash.MicroSMG : WeaponHash.Pistol, 150, true, true);
        blip = ped.AddBlip();
        blip.Color = BlipColor.Red;

        string line = who.Grudge > 0 ? "\"Remember me? I been looking for you.\""
            : who.Trait == "hothead" ? "\"Fuck you doing over here?\""
            : who.Trait == "coward" ? "\"I ain't looking for no trouble... for real.\""
            : "\"You lost, homie?\"";
        Say(who.Name + ": " + line);
    }

    private void Attack(Ped me)
    {
        angry = true;
        Function.Call(Hash.TASK_COMBAT_PED, ped.Handle, me.Handle, 0, 16);
    }

    private void Killed()
    {
        who.Dead = true;
        string news = who.Name + " is gone";

        if (who.Rank == 3)
        {
            Rival next = null;
            foreach (Rival r in rivals)
                if (!r.Dead && r.Gang == who.Gang && (next == null || r.Rank > next.Rank)) next = r;
            if (next != null)
            {
                next.Rank = 3;
                next.Grudge++;
                news = next.Name + " now runs the " + Gangs[who.Gang] + " and wants you";
            }
            else news = "The " + Gangs[who.Gang] + " have nobody left to lead";
        }

        Save();
        Say(news);
        Release();
        nextSpawn = Game.GameTime + 90000;
    }

    private void Promote(string news)
    {
        if (who.Rank < 2) who.Rank++;
        Save();
        Say(news);
        Release();
        nextSpawn = Game.GameTime + 90000;
    }

    private void Release()
    {
        if (blip != null) blip.Delete();
        if (ped != null && ped.Exists()) ped.MarkAsNoLongerNeeded();
        blip = null;
        ped = null;
    }

    // Name and rank floating over his head
    private void Tag()
    {
        Vector3 p = ped.Position;
        Function.Call(Hash.SET_DRAW_ORIGIN, p.X, p.Y, p.Z + 1.05f, 0);
        Function.Call(Hash.SET_TEXT_FONT, 4);
        Function.Call(Hash.SET_TEXT_SCALE, 0.3f, 0.3f);
        Function.Call(Hash.SET_TEXT_COLOUR, 255, 90, 90, 255);
        Function.Call(Hash.SET_TEXT_CENTRE, true);
        Function.Call(Hash.SET_TEXT_OUTLINE);
        Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
        Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, who.Name + " - " + Ranks[who.Rank]);
        Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, 0f, 0f);
        Function.Call(Hash.CLEAR_DRAW_ORIGIN);
    }

    private string FilePath() { return Path.Combine(BaseDirectory, "nemesis.txt"); }

    private void Save()
    {
        var lines = new string[rivals.Length];
        for (int i = 0; i < rivals.Length; i++)
            lines[i] = string.Format(CultureInfo.InvariantCulture, "{0},{1},{2}",
                rivals[i].Rank, rivals[i].Grudge, rivals[i].Dead);
        try { File.WriteAllLines(FilePath(), lines); } catch { }
    }

    private void Load()
    {
        try
        {
            string[] lines = File.ReadAllLines(FilePath());
            for (int i = 0; i < rivals.Length && i < lines.Length; i++)
            {
                string[] d = lines[i].Split(',');
                rivals[i].Rank = int.Parse(d[0]);
                rivals[i].Grudge = int.Parse(d[1]);
                rivals[i].Dead = bool.Parse(d[2]);
            }
        }
        catch { }
    }

    private static void Say(string text) { GTA.UI.Screen.ShowSubtitle(text, 3500); }
}
