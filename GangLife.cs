using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

// You run with one gang. Gangs stay in their hoods, rivals come for you.
public class GangLife : Script
{
    // Your gang: 0 Families, 1 Ballas, 2 Vagos, 3 Marabunta, 4 Lost, 5 Aztecas, 6 Koreans
    const int Mine = 0;
    const int MaxPeds = 12;   // kept low for a 6 GB phone

    static readonly string[] Names = { "Families", "Ballas", "Vagos", "Marabunta", "Lost MC", "Aztecas", "Korean Mob" };
    static readonly string[] Models =
        { "g_m_y_famca_01", "g_m_y_ballaorig_01", "g_m_y_mexgoon_01", "g_m_y_salvagoon_01",
          "g_m_y_lost_01", "g_m_y_azteca_01", "g_m_y_korean_01" };
    static readonly string[] Ambient =
        { "AMBIENT_GANG_FAMILY", "AMBIENT_GANG_BALLAS", "AMBIENT_GANG_MEXICAN", "AMBIENT_GANG_MARABUNTE",
          "AMBIENT_GANG_LOST", "", "" };
    static readonly Vector3[] Hoods =
    {
        new Vector3(-170f, -1620f, 34f), new Vector3(100f, -1940f, 21f), new Vector3(330f, -2050f, 21f),
        new Vector3(1250f, -1600f, 53f), new Vector3(970f, -130f, 74f), new Vector3(1930f, 3720f, 32f),
        new Vector3(-700f, -900f, 20f)
    };
    // Same spots as the white turf dots in Hustle.cs
    static readonly Vector3[] Blocks =
        { new Vector3(105f, -1940f, 20f), new Vector3(260f, -1260f, 29f), new Vector3(-180f, -1600f, 34f) };
    // Who beefs with who
    static readonly int[,] Beef = { { 0, 1 }, { 0, 2 }, { 1, 2 }, { 2, 3 }, { 3, 5 }, { 4, 5 }, { 1, 6 } };

    readonly Random rng = new Random();
    readonly int[] groups = new int[7];
    readonly List<Ped> peds = new List<Ped>();
    readonly List<Ped> crew = new List<Ped>();
    readonly List<Vehicle> cars = new List<Vehicle>();
    readonly List<Blip> blips = new List<Blip>();
    int nextSpawn, nextCruise, stood, lastTalk, lastHood = -1;
    Ped caller;
    int callAt, callGang, nextCall, nextDriveBy;
    bool callHomies;
    bool said;
    int nextTalk;
    readonly int[] heat = new int[7], nextCool = new int[7];
    readonly HashSet<int> counted = new HashSet<int>();
    int LevelOf(int g) { return heat[g] >= 6 ? 2 : heat[g] >= 2 ? 1 : 0; }   // tense, beef, war

    // The rival you have the most smoke with
    int Hottest()
    {
        int best = heat[1] >= heat[2] ? 1 : 2;
        for (int i = 0; i < 7; i++)
            if (Rivals(Mine, i) && heat[i] > heat[best]) best = i;
        return best;
    }
    int Level { get { return LevelOf(Hottest()); } }

    public GangLife()
    {
        for (int i = 0; i < 7; i++)
        {
            groups[i] = World.AddRelationshipGroup("GL_" + i).Hash;
            Blip b = World.CreateBlip(Hoods[i]);
            b.Color = i == Mine ? BlipColor.Green : Rivals(Mine, i) ? BlipColor.Red : BlipColor.White;
            blips.Add(b);
        }
        Interval = 500;
        Tick += OnTick;
        Aborted += (s, e) =>
        {
            foreach (Blip b in blips) b.Delete();
            foreach (Ped p in peds) if (p.Exists()) p.MarkAsNoLongerNeeded();
            foreach (Vehicle v in cars) if (v.Exists()) v.MarkAsNoLongerNeeded();
        };
    }

    static bool Rivals(int a, int b)
    {
        for (int i = 0; i < Beef.GetLength(0); i++)
            if ((Beef[i, 0] == a && Beef[i, 1] == b) || (Beef[i, 0] == b && Beef[i, 1] == a)) return true;
        return false;
    }

    static void Relate(int a, int b, int how)
    {
        Function.Call(Hash.SET_RELATIONSHIP_BETWEEN_GROUPS, how, a, b);
        Function.Call(Hash.SET_RELATIONSHIP_BETWEEN_GROUPS, how, b, a);
    }

    // 0 = friend, 3 = leaves you alone, 5 = hate
    void Relations(Ped me)
    {
        int player = me.RelationshipGroup.Hash;
        for (int i = 0; i < 7; i++)
        {
            int toMe = i == Mine ? 0 : Rivals(Mine, i) ? (LevelOf(i) == 2 ? 5 : 4) : 3;
            Relate(groups[i], player, toMe);
            if (Ambient[i] != "") Relate(Game.GenerateHash(Ambient[i]), player, toMe);

            for (int j = i + 1; j < 7; j++)
                Relate(groups[i], groups[j], Rivals(i, j) ? 5 : 3);
        }
    }

    void OnTick(object sender, EventArgs e)
    {
        Ped me = Game.Player.Character;
        if (me == null || !me.Exists()) return;

        Relations(me);
        Cleanup(me);
        if (me.IsDead) return;
        Orders(me);

        if (!said) { said = true; Say("GangLife v11 running"); }

        int hood = -1;
        float best = 250f;
        for (int i = 0; i < 7; i++)
        {
            float far = me.Position.DistanceTo2D(Hoods[i]);
            if (far < best) { best = far; hood = i; }
        }

        if (hood != lastHood)
        {
            lastHood = hood;
            if (hood >= 0)
            {
                Say(Names[hood] + " turf");
                nextSpawn = 0;
                nextCruise = Game.GameTime + 8000;
            }
        }

        // These run all over the map, not just in hoods
        Escalate(me);
        Calls(me);
        Attack(me);

        // Drive-bys: none while tense, random in beef, every 40 seconds in war
        bool onBlock = false;
        foreach (Vector3 block in Blocks)
            if (me.Position.DistanceTo2D(block) < 40f) onBlock = true;

        if (Level == 0 || (hood < 0 && !onBlock)) nextDriveBy = 0;
        else if (nextDriveBy == 0) nextDriveBy = Game.GameTime + NextSlide();
        else if (Game.GameTime >= nextDriveBy)
        {
            nextDriveBy = Game.GameTime + NextSlide();
            Hit(me, Hottest());
        }

        if (hood < 0) return;

        if (Game.GameTime >= nextSpawn)
        {
            nextSpawn = Game.GameTime + 10000;
            Populate(me, hood);
        }
        if (Game.GameTime >= nextCruise)
        {
            nextCruise = Game.GameTime + 120000;
            Cruise(me, hood);
        }
    }

    // A rival who sees you comes solo, calls a drive-by, or calls his homies
    void Attack(Ped me)
    {
        foreach (Ped p in World.GetNearbyPeds(me, 30f))
        {
            if (!p.Exists() || p.IsDead || p.IsInCombat || !p.IsHuman) continue;
            if (caller != null && p.Handle == caller.Handle) continue;
            int group = Function.Call<int>(Hash.GET_PED_RELATIONSHIP_GROUP_HASH, p.Handle);

            int gang = -1;
            for (int i = 0; i < 7; i++)
                if (Rivals(Mine, i) &&
                    (group == groups[i] || (Ambient[i] != "" && group == Game.GenerateHash(Ambient[i]))))
                    gang = i;

            if (gang < 0 || !Function.Call<bool>(Hash.HAS_ENTITY_CLEAR_LOS_TO_ENTITY, p.Handle, me.Handle, 17))
                continue;

            // Until it is war they only talk, unless you aim, hurt them or step up close
            bool hurt = Function.Call<bool>(Hash.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY, p.Handle, me.Handle, true);
            bool aimed = Function.Call<bool>(Hash.IS_PLAYER_FREE_AIMING_AT_ENTITY, Game.Player.Handle, p.Handle);
            if (LevelOf(gang) < 2 && !hurt && !aimed && p.Position.DistanceTo(me.Position) > 3f)
            {
                if (Game.GameTime >= nextTalk && p.Position.DistanceTo(me.Position) < 15f)
                {
                    nextTalk = Game.GameTime + 9000;
                    string[] lines = { "You lost, homie?", "Wrong block, fool.", "Keep it moving.", "We see you." };
                    Say(Names[gang] + ": " + lines[rng.Next(lines.Length)]);
                }
                continue;
            }

            int roll = LevelOf(gang) == 0 ? 0 : rng.Next(3);
            if (roll > 0 && caller == null && Game.GameTime >= nextCall && !p.IsInVehicle())
            {
                caller = p;
                callGang = gang;
                callHomies = roll == 2;
                callAt = Game.GameTime + 5000;
                nextCall = Game.GameTime + 40000;
                Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE, p.Handle, "WORLD_HUMAN_STAND_MOBILE", 0, true);
                Say("A " + Names[gang] + " member is calling it in!");
                continue;
            }
            Fight(p, me);
        }
    }

    int NextSlide() { return Level == 2 ? 40000 : rng.Next(70000, 150000); }

    // Each gang keeps its own score with you. It cools one point a minute
    void Escalate(Ped me)
    {
        var before = new int[7];
        for (int i = 0; i < 7; i++) before[i] = LevelOf(i);

        foreach (Ped p in World.GetNearbyPeds(me, 80f))
        {
            if (!p.Exists() || !Function.Call<bool>(Hash.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY, p.Handle, me.Handle, true))
                continue;
            int group = Function.Call<int>(Hash.GET_PED_RELATIONSHIP_GROUP_HASH, p.Handle);
            for (int i = 0; i < 7; i++)
            {
                if (!Rivals(Mine, i) ||
                    (group != groups[i] && (Ambient[i] == "" || group != Game.GenerateHash(Ambient[i]))))
                    continue;
                // handle counts the first hit, minus handle counts the body
                if (counted.Add(p.Handle)) { heat[i] += 1; nextCool[i] = Game.GameTime + 60000; }
                if (p.IsDead && counted.Add(-p.Handle)) { heat[i] += 2; nextCool[i] = Game.GameTime + 60000; }
            }
        }

        for (int i = 0; i < 7; i++)
        {
            if (heat[i] > 10) heat[i] = 10;
            if (heat[i] > 0 && Game.GameTime >= nextCool[i]) { heat[i]--; nextCool[i] = Game.GameTime + 60000; }
            if (LevelOf(i) == before[i]) continue;
            string state = LevelOf(i) == 2 ? "is at WAR with you" : LevelOf(i) == 1 ? "is beefing with you" : "cooled off";
            GTA.UI.Notification.Show(Names[i] + " " + state);
        }
    }

    // Drop him before the call finishes and nobody comes
    void Calls(Ped me)
    {
        if (caller == null) return;
        if (!caller.Exists() || caller.IsDead)
        {
            caller = null;
            Say("Call stopped");
            return;
        }
        if (Game.GameTime < callAt) return;

        if (callHomies) Homies(me, callGang);
        else Hit(me, callGang);
        Fight(caller, me);
        caller = null;
    }

    static void Fight(Ped p, Ped target)
    {
        // Gun out first, so it is never a fist fight
        p.Weapons.Give(WeaponHash.Pistol, 90, true, true);
        Function.Call(Hash.SET_PED_COMBAT_ATTRIBUTES, p.Handle, 2, true);
        Function.Call(Hash.SET_PED_COMBAT_ATTRIBUTES, p.Handle, 46, true);
        Function.Call(Hash.TASK_COMBAT_PED, p.Handle, target.Handle, 0, 16);
    }

    void Homies(Ped me, int gang)
    {
        if (peds.Count > MaxPeds) return;
        var model = new Model(Models[gang]);
        if (!model.Request(2000)) return;
        Vector3 at = World.GetNextPositionOnSidewalk(me.Position.Around(30f));
        for (int i = 0; i < 2; i++)
        {
            Ped p = Arm(World.CreatePed(model, at + new Vector3(i * 1.3f, 0f, 0f)), gang);
            if (p != null) Fight(p, me);
        }
        model.MarkAsNoLongerNeeded();
        Say("His homies are pulling up!");
    }

    // A car of locals rolling through their own hood
    void Cruise(Ped me, int gang)
    {
        if (cars.Count >= 3 || peds.Count > MaxPeds - 2) return;
        var car = new Model("buccaneer");
        var model = new Model(Models[gang]);
        if (!car.Request(1500) || !model.Request(1500)) return;

        Vehicle veh = World.CreateVehicle(car, World.GetNextPositionOnStreet(me.Position.Around(60f), true));
        if (veh == null) return;
        cars.Add(veh);
        Ped driver = Arm(veh.CreatePedOnSeat(VehicleSeat.Driver, model), gang);
        Arm(veh.CreatePedOnSeat(VehicleSeat.Passenger, model), gang);
        if (driver != null)
            Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, driver.Handle, veh.Handle, 9f, 786603);
        car.MarkAsNoLongerNeeded();
        model.MarkAsNoLongerNeeded();
    }

    Ped Arm(Ped p, int gang)
    {
        if (p == null) return null;
        Function.Call(Hash.SET_PED_RELATIONSHIP_GROUP_HASH, p.Handle, groups[gang]);
        p.Weapons.Give(WeaponHash.Pistol, 90, false, true);
        if (gang == Mine) Function.Call(Hash.SET_CAN_ATTACK_FRIENDLY, p.Handle, false, false);
        peds.Add(p);
        return p;
    }

    void Populate(Ped me, int gang)
    {
        int here = peds.FindAll(p => p.Exists() && p.IsAlive && p.Model == new Model(Models[gang])).Count;
        if (here >= 4 || peds.Count >= MaxPeds) return;

        // Spawn on a sidewalk near you so they are actually seen
        Vector3 at = World.GetNextPositionOnSidewalk(me.Position.Around(rng.Next(25, 50)));
        // Skip sewers, roofs and anywhere outside the hood
        if (me.Position.DistanceTo(at) < 12f || Math.Abs(at.Z - me.Position.Z) > 4f ||
            at.DistanceTo2D(Hoods[gang]) > 150f) return;

        var model = new Model(Models[gang]);
        if (!model.Request(1500)) return;
        for (int i = here; i < 4 && peds.Count < MaxPeds; i++)
        {
            Ped p = Arm(World.CreatePed(model, at + new Vector3(i * 1.3f, 0f, 0f)), gang);
            if (p == null) continue;
            string[] acts = { "WORLD_HUMAN_HANG_OUT_STREET", "WORLD_HUMAN_SMOKING", "WORLD_HUMAN_DRINKING" };
            Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE, p.Handle, acts[rng.Next(acts.Length)], 0, true);
        }
        model.MarkAsNoLongerNeeded();
    }

    // Stand still next to your own to call them. Do it again to send them off
    void Orders(Ped me)
    {
        if (me.IsInVehicle() || me.Velocity.Length() > 0.3f) { stood = 0; return; }

        Ped near = peds.Find(p => p.Exists() && p.IsAlive && me.Position.DistanceTo(p.Position) < 2.5f &&
            Function.Call<int>(Hash.GET_PED_RELATIONSHIP_GROUP_HASH, p.Handle) == groups[Mine]);
        if (near == null) { stood = 0; lastTalk = 0; return; }
        if (near.Handle == lastTalk) return;

        stood += Interval;
        if (stood < 2000) return;
        stood = 0;
        lastTalk = near.Handle;

        if (crew.Contains(near))
        {
            crew.Remove(near);
            Function.Call(Hash.REMOVE_PED_FROM_GROUP, near.Handle);
            near.Task.ClearAll();
            Say("Stay on the block");
        }
        else if (crew.Count < 3)
        {
            int squad = Function.Call<int>(Hash.GET_PED_GROUP_INDEX, me.Handle);
            Function.Call(Hash.SET_PED_AS_GROUP_LEADER, me.Handle, squad);
            Function.Call(Hash.SET_PED_AS_GROUP_MEMBER, near.Handle, squad);
            crew.Add(near);
            Say("Homie is rolling with you");
        }
    }

    // A car pulls up and both of them open fire
    void Hit(Ped me, int gang)
    {
        var car = new Model("buccaneer");
        var model = new Model(Models[gang]);
        if (!car.Request(2000) || !model.Request(2000)) return;

        Vehicle veh = World.CreateVehicle(car, World.GetNextPositionOnStreet(me.Position.Around(45f), true));
        if (veh == null) return;
        cars.Add(veh);

        Ped driver = Arm(veh.CreatePedOnSeat(VehicleSeat.Driver, model), gang);
        Ped shooter = Arm(veh.CreatePedOnSeat(VehicleSeat.Passenger, model), gang);
        if (driver != null) Fight(driver, me);
        if (shooter != null) Fight(shooter, me);
        Say(Names[gang] + " spinning the block!");
        car.MarkAsNoLongerNeeded();
        model.MarkAsNoLongerNeeded();
    }

    void Cleanup(Ped me)
    {
        crew.RemoveAll(p => !p.Exists() || p.IsDead);
        peds.RemoveAll(p =>
        {
            if (!p.Exists()) return true;
            if (p.IsAlive && (crew.Contains(p) || p.Position.DistanceTo(me.Position) < 160f)) return false;
            p.MarkAsNoLongerNeeded();
            return true;
        });
        cars.RemoveAll(v =>
        {
            if (!v.Exists()) return true;
            Ped driver = v.Driver;
            if (v.Position.DistanceTo(me.Position) < 160f && driver != null && driver.IsAlive) return false;
            v.MarkAsNoLongerNeeded();
            return true;
        });
    }

    static void Say(string text) { GTA.UI.Screen.ShowSubtitle(text, 2500); }
}
