using System;
using System.Collections.Generic;
using System.IO;
using GTA;
using GTA.Math;
using GTA.Native;

// One homie can be a rat. He tips off the cops until you find out who and deal with him
public class Snitches : Script
{
    private static readonly string[] Names = { "Lil Dre", "Tay", "Pookie", "June", "Man-Man", "Boo" };
    private static readonly string[] BlockNames = { "Forum Dr", "Strawberry Ave", "Grove St" };
    private static readonly Vector3[] Blocks =
        { new Vector3(-180f, -1600f, 34f), new Vector3(260f, -1260f, 29f), new Vector3(105f, -1940f, 20f) };
    private static readonly Vector3 OldHead = new Vector3(-45f, -1455f, 31f);

    private readonly Random rng = new Random();
    private readonly HashSet<int> checkedPeds = new HashSet<int>();
    private Ped homie, rat;          // homie = him while in your crew, rat = him on his block
    private Blip headBlip, blockBlip;
    private bool active, known, running;
    private int name, block, hold, nextTip, nextRoll, shown;

    public Snitches()
    {
        Load();
        Tick += OnTick;
        Aborted += (s, e) => { Drop(ref headBlip); Drop(ref blockBlip); Release(); };
        Interval = 500;
    }

    private void OnTick(object sender, EventArgs e)
    {
        Ped me = Game.Player.Character;
        if (me == null || !me.Exists() || me.IsDead) return;

        if (!active) { Recruit(me); return; }

        Tips();
        if (!known) AskAround(me);
        else Hunt(me);
    }

    // Every new homie gets one secret roll: 1 in 4 he is a rat
    private void Recruit(Ped me)
    {
        if (Game.GameTime < nextRoll) return;
        int group = Function.Call<int>(Hash.GET_PED_GROUP_INDEX, me.Handle);

        foreach (Ped p in World.GetNearbyPeds(me, 20f))
        {
            if (!p.Exists() || p.IsDead || !Function.Call<bool>(Hash.IS_PED_GROUP_MEMBER, p.Handle, group)) continue;
            if (!checkedPeds.Add(p.Handle) || rng.Next(4) != 0) continue;

            homie = p;
            active = true;
            known = false;
            name = rng.Next(Names.Length);
            block = rng.Next(Blocks.Length);
            nextTip = Game.GameTime + rng.Next(120000, 240000);
            Save();
            return;
        }
    }

    // A tip is a police pickup, or a raid if you own a trap
    private void Tips()
    {
        if (nextTip == 0) nextTip = Game.GameTime + 180000;
        if (Game.GameTime < nextTip) return;
        nextTip = Game.GameTime + rng.Next(240000, 420000);

        if (OwnsTrap() && rng.Next(2) == 0) Traps.Tip = true;
        else Game.Player.WantedLevel = Math.Max(Game.Player.WantedLevel, 2);

        shown = Math.Max(shown, 1);
        Save();
        Say("Somebody talking. Go see the old head (yellow dot)");
    }

    // Stand by the old head to buy the name. He only shows after the first tip
    private void AskAround(Ped me)
    {
        if (shown == 0) return;
        if (headBlip == null) headBlip = Mark(OldHead, BlipColor.Yellow, "Old head");

        if (me.IsInVehicle() || me.Position.DistanceTo2D(OldHead) > 4f) { hold = 0; return; }
        if (Game.Player.Money < 1000) { Say("Old head: a name cost $1000"); return; }

        hold += Interval;
        Say("Old head is talking...");
        if (hold < 3000) return;

        hold = 0;
        Game.Player.Money -= 1000;
        known = true;
        Drop(ref headBlip);

        // He hears you know and leaves the crew
        if (homie != null && homie.Exists())
        {
            Function.Call(Hash.REMOVE_PED_FROM_GROUP, homie.Handle);
            homie.MarkAsNoLongerNeeded();
            homie.Delete();
        }
        homie = null;
        Save();
        Say("Old head: it's " + Names[name] + ". He hiding on " + BlockNames[block]);
    }

    // His block turns red. He runs when he sees you
    private void Hunt(Ped me)
    {
        if (blockBlip == null) blockBlip = Mark(Blocks[block], BlipColor.Red, Names[name] + " (rat)");
        float far = me.Position.DistanceTo2D(Blocks[block]);

        if (rat == null)
        {
            if (far > 100f) return;
            var model = new Model("g_m_y_famca_01");
            if (!model.Request(1500)) return;
            rat = World.CreatePed(model, World.GetNextPositionOnSidewalk(Blocks[block].Around(15f)));
            model.MarkAsNoLongerNeeded();
            if (rat == null) return;
            rat.AddBlip().Color = BlipColor.Red;
            running = false;
            Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE, rat.Handle, "WORLD_HUMAN_SMOKING", 0, true);
            return;
        }

        if (!rat.Exists()) { rat = null; return; }
        if (rat.IsDead) { Done(); return; }
        if (rat.Position.DistanceTo(me.Position) > 250f) { Release(); Say(Names[name] + " got away. Check his block again"); return; }

        if (!running && rat.Position.DistanceTo(me.Position) < 15f)
        {
            running = true;
            rat.Task.ClearAll();
            Function.Call(Hash.TASK_SMART_FLEE_PED, rat.Handle, me.Handle, 300f, -1, false, false);
            Say(Names[name] + ": Aw hell nah!");
        }
    }

    private void Done()
    {
        Say(Names[name] + " won't be talking no more");
        active = false;
        known = false;
        shown = 0;
        nextTip = 0;
        nextRoll = Game.GameTime + 600000;   // no new rat for 10 minutes
        Drop(ref blockBlip);
        Release();
        Save();
    }

    private void Release()
    {
        if (rat != null && rat.Exists())
        {
            if (rat.AttachedBlip != null) rat.AttachedBlip.Delete();
            rat.MarkAsNoLongerNeeded();
        }
        rat = null;
    }

    private static Blip Mark(Vector3 at, BlipColor color, string label)
    {
        Blip b = World.CreateBlip(at);
        b.Color = color;
        b.Name = label;
        return b;
    }

    private static void Drop(ref Blip b)
    {
        if (b != null) b.Delete();
        b = null;
    }

    private bool OwnsTrap()
    {
        try { return File.ReadAllText(Path.Combine(BaseDirectory, "traps.txt")).Contains("True"); }
        catch { return false; }
    }

    private string FilePath() { return Path.Combine(BaseDirectory, "rat.txt"); }

    private void Save()
    {
        try { File.WriteAllText(FilePath(), active + "," + known + "," + name + "," + block + "," + shown); }
        catch { }
    }

    private void Load()
    {
        try
        {
            string[] d = File.ReadAllText(FilePath()).Split(',');
            active = bool.Parse(d[0]);
            known = bool.Parse(d[1]);
            name = int.Parse(d[2]) % Names.Length;
            block = int.Parse(d[3]) % Blocks.Length;
            shown = int.Parse(d[4]);
        }
        catch { active = false; }
    }

    private static void Say(string text) { GTA.UI.Screen.ShowSubtitle(text, 3000); }
}
