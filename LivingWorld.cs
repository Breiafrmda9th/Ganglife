using System;
using System.Collections.Generic;
using System.IO;
using GTA;
using GTA.Math;
using GTA.Native;

// Gangs earn money, raid each other and take blocks while you are elsewhere
public class LivingWorld : Script
{
    private static readonly string[] Names = { "Families", "Ballas", "Vagos", "Marabunta", "Lost MC", "Aztecas", "Koreans" };
    private static readonly int[] Colors = { 2, 27, 5, 3, 40, 38, 47 };   // map dot colour per gang
    private static readonly Vector3[] Blocks =
    {
        new Vector3(-170f, -1620f, 34f), new Vector3(100f, -1940f, 21f), new Vector3(330f, -2050f, 21f),
        new Vector3(1250f, -1600f, 53f), new Vector3(970f, -130f, 74f), new Vector3(1930f, 3720f, 32f),
        new Vector3(-700f, -900f, 20f)
    };

    private readonly Random rng = new Random();
    private readonly int[] owner = { 0, 1, 2, 3, 4, 5, 6 };
    private readonly int[] cash = { 500, 500, 500, 500, 500, 500, 500 };
    private readonly Blip[] blips = new Blip[7];
    private readonly HashSet<int> counted = new HashSet<int>();
    private int nextRound = -1, taken, lastBlock = -1;

    public LivingWorld()
    {
        Load();
        for (int i = 0; i < 7; i++) Mark(i);
        Tick += OnTick;
        Aborted += (s, e) => { foreach (Blip b in blips) if (b != null) b.Delete(); };
        Interval = 1000;
    }

    private void OnTick(object sender, EventArgs e)
    {
        Ped me = Game.Player.Character;
        if (me == null || !me.Exists() || me.IsDead) return;
        if (nextRound < 0) nextRound = Game.GameTime + 120000;

        Retake(me);
        if (Game.GameTime < nextRound) return;
        nextRound = Game.GameTime + 120000;   // one round every 2 minutes
        Round(me);
    }

    // Every block pays its owner, then one gang tries a raid
    private void Round(Ped me)
    {
        for (int i = 0; i < 7; i++) cash[owner[i]] = Math.Min(20000, cash[owner[i]] + 200);

        int mine = 0;
        foreach (int o in owner) if (o == 0) mine++;
        int pay = Math.Min(400, mine * 100);
        Game.Player.Money += pay;

        int attacker = rng.Next(1, 7);   // you lead the Families, so they do not raid alone
        int block = rng.Next(7);
        if (owner[block] == attacker || cash[attacker] < 300 ||
            me.Position.DistanceTo2D(Blocks[block]) < 250f) { Save(); return; }   // only away from you

        int defender = owner[block];
        cash[attacker] -= 300;
        int attack = cash[attacker] + rng.Next(2000);
        int defence = cash[defender] + rng.Next(2000) + 300;

        if (attack > defence)
        {
            cash[attacker] += cash[defender] / 4;
            cash[defender] -= cash[defender] / 4;
            owner[block] = attacker;
            Mark(block);
            Say("News: " + Names[attacker] + " took the " + Names[block] + " block from " + Names[defender]);
        }
        else
            Say("News: " + Names[defender] + " held off the " + Names[attacker]);
        Save();
    }

    // Drop 5 of the owner's people on a block to take it for the Families
    private void Retake(Ped me)
    {
        int block = -1;
        for (int i = 0; i < 7; i++)
            if (owner[i] != 0 && me.Position.DistanceTo2D(Blocks[i]) < 100f) block = i;
        if (block != lastBlock) { lastBlock = block; taken = 0; counted.Clear(); }
        if (block < 0) return;

        string[] models = { "g_m_y_famca_01", "g_m_y_ballaorig_01", "g_m_y_mexgoon_01", "g_m_y_salvagoon_01",
                            "g_m_y_lost_01", "g_m_y_azteca_01", "g_m_y_korean_01" };
        var model = new Model(models[owner[block]]);

        foreach (Ped p in World.GetNearbyPeds(me, 80f))
        {
            if (!p.Exists() || !p.IsDead || p.Model != model || counted.Contains(p.Handle)) continue;
            if (!Function.Call<bool>(Hash.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY, p.Handle, me.Handle, true)) continue;
            counted.Add(p.Handle);
            taken++;
            Say("Taking the block: " + taken + "/5");
        }

        if (taken < 5) return;
        owner[block] = 0;
        Mark(block);
        Save();
        Say("The Families run the " + Names[block] + " block now");
    }

    private void Mark(int i)
    {
        if (blips[i] != null) blips[i].Delete();
        blips[i] = World.CreateBlip(Blocks[i] + new Vector3(40f, 40f, 0f));
        blips[i].Color = (BlipColor)Colors[owner[i]];
        blips[i].Scale = 0.7f;
        blips[i].Name = "Turf: " + Names[owner[i]];
    }

    private string FilePath() { return Path.Combine(BaseDirectory, "living-world.txt"); }

    private void Save()
    {
        var lines = new string[7];
        for (int i = 0; i < 7; i++) lines[i] = owner[i] + "," + cash[i];
        try { File.WriteAllLines(FilePath(), lines); } catch { }
    }

    private void Load()
    {
        try
        {
            string[] lines = File.ReadAllLines(FilePath());
            for (int i = 0; i < 7; i++)
            {
                string[] d = lines[i].Split(',');
                owner[i] = int.Parse(d[0]);
                cash[i] = int.Parse(d[1]);
            }
        }
        catch { }
    }

    private static void Say(string text) { GTA.UI.Screen.ShowSubtitle(text, 4000); }
}
