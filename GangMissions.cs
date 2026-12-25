using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

// Turf wars and hood missions for the Families. Works next to GangLife.cs
public class GangMissions : Script
{
    enum Job { None, Slide, Payback, Snatch, Rescue, War }

    static readonly string[] Names = { "Families", "Ballas", "Vagos" };
    static readonly string[] Models = { "g_m_y_famca_01", "g_m_y_ballaorig_01", "g_m_y_mexgoon_01" };
    static readonly Vector3[] Hoods =
        { new Vector3(-170f, -1620f, 34f), new Vector3(100f, -1940f, 21f), new Vector3(330f, -2050f, 21f) };
    static readonly Vector3 Board = new Vector3(-155f, -1600f, 35f);   // mission dot on your block

    readonly Random rng = new Random();
    readonly int[] groups = new int[3];
    readonly int[] owner = { 0, 1, 2 };            // who holds each block right now
    readonly Blip[] lost = new Blip[3];
    readonly List<Ped> homies = new List<Ped>();
    readonly List<Ped> opps = new List<Ped>();
    Ped captive;
    Blip board, goal;

    Job job = Job.None;
    int step, turn, enemy = 1, warBlock, attacker, deadHomies, timeLeft, nextWar = -1;

    public GangMissions()
    {
        for (int i = 0; i < 3; i++)
            groups[i] = World.AddRelationshipGroup("GL_" + i).Hash;   // same groups GangLife uses
        board = Marker(Board, BlipColor.Blue);
        Interval = 500;
        Tick += OnTick;
        Aborted += (s, e) =>
        {
            End();
            board.Delete();
            foreach (Blip b in lost) if (b != null) b.Delete();
        };
    }

    void OnTick(object sender, EventArgs e)
    {
        Ped me = Game.Player.Character;
        if (me == null || !me.Exists()) return;
        if (nextWar < 0) nextWar = Game.GameTime + 240000;

        if (me.IsDead)
        {
            if (job != Job.None) { Say("Mission failed"); End(); }
            return;
        }

        foreach (Ped h in homies.ToArray())
            if (!h.Exists() || h.IsDead) { homies.Remove(h); deadHomies++; Say("We lost a homie"); }

        if (job == Job.None)
        {
            if (Game.GameTime >= nextWar) StartWar();
            else if (!me.IsInVehicle() && me.Position.DistanceTo2D(Board) < 3f) StartMission(me);
            return;
        }

        if (job == Job.War) War(me);
        else Mission(me);
    }

    // Walk into the blue dot. Missions go in order, payback jumps the line
    void StartMission(Ped me)
    {
        enemy = rng.Next(1, 3);
        if (deadHomies > 0) job = Job.Payback;
        else
        {
            Job[] list = { Job.Slide, Job.Snatch, Job.Rescue };
            job = list[turn % list.Length];
            turn++;
        }
        step = 0;
        AddHomies(me, 2);
        goal = Marker(Hoods[enemy], BlipColor.Red);
        goal.ShowRoute = true;

        if (job == Job.Slide) Say("Slide on the " + Names[enemy] + " block");
        else if (job == Job.Payback) Say("Payback for the homies. Hit the " + Names[enemy]);
        else if (job == Job.Snatch) Say("Grab one of the " + Names[enemy]);
        else Say("The " + Names[enemy] + " got our boy. Go get him");
    }

    void Mission(Ped me)
    {
        // step 0: get there
        if (step == 0)
        {
            if (me.Position.DistanceTo2D(Hoods[enemy]) > 80f) return;
            int count = job == Job.Payback ? 6 : 4;
            Spawn(opps, enemy, count, Hoods[enemy]);
            if (opps.Count == 0) return;
            foreach (Ped p in opps) Fight(p, me);
            if (job == Job.Rescue)
            {
                captive = Make(0, Ground(Hoods[enemy], 6f));
                if (captive != null)
                {
                    captive.IsInvincible = true;
                    Function.Call(Hash.TASK_HANDS_UP, captive.Handle, -1, 0, -1, false);
                }
            }
            step = 1;
            return;
        }

        // step 1: clear the opps
        if (step == 1)
        {
            if (me.Position.DistanceTo2D(Hoods[enemy]) > 250f) { Say("Mission failed, you dipped"); End(); return; }
            int alive = opps.FindAll(p => p.Exists() && p.IsAlive).Count;

            if (job == Job.Snatch && alive == 1)
            {
                captive = opps.Find(p => p.Exists() && p.IsAlive);
                opps.Remove(captive);
                Function.Call(Hash.REMOVE_ALL_PED_WEAPONS, captive.Handle, true);
                Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, captive.Handle, true);
                Function.Call(Hash.TASK_HANDS_UP, captive.Handle, -1, me.Handle, -1, false);
                Say("Walk up and grab him");
                step = 2;
            }
            else if (alive == 0)
            {
                if (job == Job.Rescue && captive != null) { Say("Walk up and free him"); step = 2; }
                else Win(job == Job.Payback ? 6000 : 4000);
            }
            return;
        }

        // step 2: walk up to him. step 3: bring him home
        if (captive == null || !captive.Exists() || captive.IsDead) { Say("Mission failed, he's gone"); End(); return; }

        if (step == 2)
        {
            if (me.Position.DistanceTo(captive.Position) > 3f) return;
            captive.Task.ClearAll();
            Join(me, captive);
            goal.Delete();
            goal = Marker(Hoods[0], BlipColor.Green);
            goal.ShowRoute = true;
            Say("Bring him back to the block");
            step = 3;
        }
        else if (me.Position.DistanceTo2D(Hoods[0]) < 25f && captive.Position.DistanceTo(me.Position) < 15f)
            Win(job == Job.Rescue ? 5000 : 7000);
    }

    // Every few minutes a gang rolls on a block
    void StartWar()
    {
        job = Job.War;
        step = 0;
        warBlock = rng.Next(3);
        do attacker = rng.Next(3); while (attacker == owner[warBlock]);
        timeLeft = 240000;
        goal = Marker(Hoods[warBlock], BlipColor.Yellow);
        goal.IsFlashing = true;
        Say(Names[attacker] + " are taking over the " + Names[warBlock] + " block!");
    }

    void War(Ped me)
    {
        float far = me.Position.DistanceTo2D(Hoods[warBlock]);
        timeLeft -= Interval;

        if (step == 0)
        {
            if (far < 80f && attacker != 0)
            {
                // you defend: the attackers show up
                Spawn(opps, attacker, 6, Hoods[warBlock]);
                if (opps.Count == 0) return;
                foreach (Ped p in opps) Fight(p, me);
                AddHomies(me, 2);
                step = 1;
            }
            else if (timeLeft <= 0) { Take(warBlock, attacker); End(); }
            return;
        }

        if (far > 250f) { Take(warBlock, attacker); End(); return; }
        if (opps.Exists(p => p.Exists() && p.IsAlive)) return;

        Take(warBlock, warBlock == 0 ? 0 : owner[warBlock]);
        Win(5000);
    }

    void Take(int block, int gang)
    {
        owner[block] = gang;
        if (lost[block] != null) lost[block].Delete();
        lost[block] = null;
        if (gang == block) return;

        // small marker beside the block shows the new owner
        lost[block] = Marker(Hoods[block] + new Vector3(30f, 30f, 0f),
            gang == 0 ? BlipColor.Green : BlipColor.Red);
        Say(Names[gang] + " now hold the " + Names[block] + " block");
    }

    void AddHomies(Ped me, int count)
    {
        for (int i = homies.Count; i < count; i++)
        {
            Ped h = Make(0, me.Position + me.RightVector * (1.5f + i));
            if (h == null) continue;
            homies.Add(h);
            Join(me, h);
        }
    }

    static void Join(Ped me, Ped p)
    {
        int squad = Function.Call<int>(Hash.GET_PED_GROUP_INDEX, me.Handle);
        Function.Call(Hash.SET_PED_AS_GROUP_LEADER, me.Handle, squad);
        Function.Call(Hash.SET_PED_AS_GROUP_MEMBER, p.Handle, squad);
    }

    Ped Make(int gang, Vector3 at)
    {
        var model = new Model(Models[gang]);
        if (!model.Request(2000)) return null;
        Ped p = World.CreatePed(model, at);
        model.MarkAsNoLongerNeeded();
        if (p == null) return null;
        Function.Call(Hash.SET_PED_RELATIONSHIP_GROUP_HASH, p.Handle, groups[gang]);
        p.Weapons.Give(WeaponHash.Pistol, 120, gang != 0, true);
        if (gang == 0) Function.Call(Hash.SET_CAN_ATTACK_FRIENDLY, p.Handle, false, false);
        return p;
    }

    void Spawn(List<Ped> list, int gang, int count, Vector3 around)
    {
        for (int i = 0; i < count; i++)
        {
            Ped p = Make(gang, Ground(around, 8f + i * 3f));
            if (p != null) list.Add(p);
        }
    }

    static Vector3 Ground(Vector3 around, float radius)
    {
        return World.GetNextPositionOnSidewalk(around.Around(radius));
    }

    static void Fight(Ped p, Ped target)
    {
        Function.Call(Hash.SET_PED_COMBAT_ATTRIBUTES, p.Handle, 46, true);
        Function.Call(Hash.TASK_COMBAT_PED, p.Handle, target.Handle, 0, 16);
    }

    void Win(int pay)
    {
        if (job == Job.Payback) deadHomies = 0;
        Game.Player.Money += pay;
        Say("Hood mission done: $" + pay);
        End();
    }

    void End()
    {
        foreach (Ped p in opps) if (p.Exists()) p.MarkAsNoLongerNeeded();
        opps.Clear();
        foreach (Ped h in homies)
            if (h.Exists())
            {
                Function.Call(Hash.REMOVE_PED_FROM_GROUP, h.Handle);
                h.MarkAsNoLongerNeeded();
            }
        homies.Clear();
        if (captive != null && captive.Exists())
        {
            captive.IsInvincible = false;
            Function.Call(Hash.REMOVE_PED_FROM_GROUP, captive.Handle);
            captive.MarkAsNoLongerNeeded();
        }
        captive = null;
        if (goal != null) goal.Delete();
        goal = null;
        job = Job.None;
        nextWar = Game.GameTime + rng.Next(360000, 540000);
    }

    static Blip Marker(Vector3 at, BlipColor color)
    {
        Blip b = World.CreateBlip(at);
        b.Color = color;
        return b;
    }

    static void Say(string text) { GTA.UI.Screen.ShowSubtitle(text, 3000); }
}
