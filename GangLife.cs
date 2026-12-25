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
    int nextSpawn, nextDriveBy, nextCruise, stood, lastTalk, lastHood = -1, nextRoam;
    bool said;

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
        if (a == Mine || b == Mine) return a != b;   // everybody is your opp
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
            int toMe = i == Mine ? 0 : Rivals(Mine, i) ? 5 : 3;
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

        if (!said) { said = true; Say("GangLife v6 running"); }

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
        Attack(me);
        Roam(me);

        bool onBlock = false;
        foreach (Vector3 block in Blocks)
            if (me.Position.DistanceTo2D(block) < 40f) onBlock = true;
        bool inCity = me.Position.Y < 100f && me.Position.X > -1900f && me.Position.X < 1450f;
        if (hood < 0 && !onBlock && !inCity) { nextDriveBy = 0; return; }

        // First drive-by after 8 seconds, then every 25 to 40
        if (nextDriveBy == 0) nextDriveBy = Game.GameTime + 8000;
        if (Game.GameTime >= nextDriveBy)
        {
            nextDriveBy = Game.GameTime + rng.Next(25000, 40000);
            Hit(me);
        }
        if (hood < 0) return;

        if (Game.GameTime >= nextSpawn)
        {
            nextSpawn = Game.GameTime + 10000;
            Populate(me, hood);
        }
        if (Game.GameTime >= nextCruise)
        {
            nextCruise = Game.GameTime + 40000;
            Cruise(me, hood);
        }
    }

    // Any rival who sees you pulls a gun, including the game's own gang members
    void Attack(Ped me)
    {
        foreach (Ped p in World.GetNearbyPeds(me, 50f))
        {
            if (!p.Exists() || p.IsDead || p.IsInCombat || !p.IsHuman) continue;
            int group = Function.Call<int>(Hash.GET_PED_RELATIONSHIP_GROUP_HASH, p.Handle);

            bool rival = false;
            for (int i = 0; i < 7; i++)
                if (Rivals(Mine, i) &&
                    (group == groups[i] || (Ambient[i] != "" && group == Game.GenerateHash(Ambient[i]))))
                    rival = true;

            if (!rival || !Function.Call<bool>(Hash.HAS_ENTITY_CLEAR_LOS_TO_ENTITY, p.Handle, me.Handle, 17))
                continue;

            // Gun out first, so it is never a fist fight
            p.Weapons.Give(WeaponHash.Pistol, 90, true, true);
            Function.Call(Hash.SET_PED_COMBAT_ATTRIBUTES, p.Handle, 2, true);
            Function.Call(Hash.SET_PED_COMBAT_ATTRIBUTES, p.Handle, 46, true);
            Function.Call(Hash.TASK_COMBAT_PED, p.Handle, me.Handle, 0, 16);
        }
    }

    // Small groups from any gang show up around the city side of the map
    void Roam(Ped me)
    {
        if (Game.GameTime < nextRoam) return;
        nextRoam = Game.GameTime + 25000;

        Vector3 pos = me.Position;
        bool city = pos.Y < 100f && pos.X > -1900f && pos.X < 1450f;
        if (!city || peds.Count > MaxPeds - 3) return;

        int gang = rng.Next(7);

        Vector3 at = World.GetNextPositionOnSidewalk(pos.Around(rng.Next(40, 65)));
        if (pos.DistanceTo(at) < 25f) return;

        var model = new Model(Models[gang]);
        if (!model.Request(1500)) return;
        for (int i = 0; i < 3; i++)
        {
            Ped p = Arm(World.CreatePed(model, at + new Vector3(i * 1.3f, 0f, 0f)), gang);
            if (p != null) Function.Call(Hash.TASK_WANDER_IN_AREA, p.Handle, at.X, at.Y, at.Z, 25f, 2f, 5f);
        }
        model.MarkAsNoLongerNeeded();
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
        if (me.Position.DistanceTo(at) < 12f) return;

        var model = new Model(Models[gang]);
        if (!model.Request(1500)) return;
        for (int i = here; i < 4 && peds.Count < MaxPeds; i++)
        {
            Ped p = Arm(World.CreatePed(model, at + new Vector3(i * 1.3f, 0f, 0f)), gang);
            if (p != null) Function.Call(Hash.TASK_WANDER_IN_AREA, p.Handle, at.X, at.Y, at.Z, 8f, 2f, 5f);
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

    // A rival car pulls up on you and both of them open fire
    void Hit(Ped me)
    {
        var rivals = new List<int>();
        for (int i = 0; i < 7; i++)
            if (Rivals(Mine, i)) rivals.Add(i);
        int gang = rivals[rng.Next(rivals.Count)];

        var car = new Model("buccaneer");
        var model = new Model(Models[gang]);
        if (!car.Request(2000) || !model.Request(2000)) { nextDriveBy = Game.GameTime + 5000; return; }

        Vehicle veh = World.CreateVehicle(car, World.GetNextPositionOnStreet(me.Position.Around(35f), true));
        if (veh == null) { nextDriveBy = Game.GameTime + 5000; return; }
        cars.Add(veh);

        Ped driver = Arm(veh.CreatePedOnSeat(VehicleSeat.Driver, model), gang);
        Ped shooter = Arm(veh.CreatePedOnSeat(VehicleSeat.Passenger, model), gang);
        foreach (Ped p in new[] { driver, shooter })
        {
            if (p == null) continue;
            Function.Call(Hash.SET_PED_COMBAT_ATTRIBUTES, p.Handle, 2, true);   // may shoot from the car
            Function.Call(Hash.SET_PED_COMBAT_ATTRIBUTES, p.Handle, 46, true);  // will not back down
            Function.Call(Hash.TASK_COMBAT_PED, p.Handle, me.Handle, 0, 16);
        }
        Say(Names[gang] + " pulling up!");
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
            if (v.Position.DistanceTo(me.Position) < 160f) return false;
            v.MarkAsNoLongerNeeded();
            return true;
        });
    }

    static void Say(string text) { GTA.UI.Screen.ShowSubtitle(text, 2500); }
}
