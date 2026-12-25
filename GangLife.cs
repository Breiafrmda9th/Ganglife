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
    // Who beefs with who
    static readonly int[,] Beef = { { 0, 1 }, { 0, 2 }, { 1, 2 }, { 2, 3 }, { 3, 5 }, { 4, 5 }, { 1, 6 } };

    readonly Random rng = new Random();
    readonly int[] groups = new int[7];
    readonly List<Ped> peds = new List<Ped>();
    readonly List<Ped> crew = new List<Ped>();
    readonly List<Vehicle> cars = new List<Vehicle>();
    readonly List<Blip> blips = new List<Blip>();
    int nextSpawn, nextDriveBy, nextCruise, stood, lastTalk, lastHood = -1;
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

        if (!said) { said = true; Say("GangLife v3 running"); }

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
                nextDriveBy = Game.GameTime + 20000;
            }
        }
        if (hood < 0) return;   // nothing happens outside real gang hoods

        Attack(me);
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
        if (Game.GameTime >= nextDriveBy)
        {
            nextDriveBy = Game.GameTime + rng.Next(45000, 75000);
            DriveBy(me, hood);
        }
    }

    // Rivals on foot go at you when you get close
    void Attack(Ped me)
    {
        foreach (Ped p in peds)
        {
            if (!p.Exists() || p.IsDead || p.IsInCombat || p.IsInVehicle()) continue;
            if (p.Position.DistanceTo(me.Position) > 35f) continue;
            int group = Function.Call<int>(Hash.GET_PED_RELATIONSHIP_GROUP_HASH, p.Handle);
            for (int i = 0; i < 7; i++)
                if (group == groups[i] && Rivals(Mine, i))
                    Function.Call(Hash.TASK_COMBAT_PED, p.Handle, me.Handle, 0, 16);
        }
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

    // In your hood or a rival hood they come for you. Elsewhere, gangs hit each other
    void DriveBy(Ped me, int hood)
    {
        bool onMe = hood == Mine || Rivals(Mine, hood);
        var attackers = new List<int>();
        for (int i = 0; i < 7; i++)
            if (Rivals(i, onMe ? Mine : hood)) attackers.Add(i);
        if (attackers.Count == 0) return;
        int gang = attackers[rng.Next(attackers.Count)];

        Ped target = me;
        if (!onMe)
        {
            var model = new Model(Models[hood]);
            target = peds.Find(p => p.Exists() && p.IsAlive && p.Model == model);
            if (target == null) return;
        }

        var car = new Model("buccaneer");
        var shooterModel = new Model(Models[gang]);
        if (!car.Request(1500) || !shooterModel.Request(1500)) return;

        Vehicle veh = World.CreateVehicle(car, World.GetNextPositionOnStreet(target.Position.Around(70f), true));
        if (veh == null) return;
        cars.Add(veh);
        Ped driver = Arm(veh.CreatePedOnSeat(VehicleSeat.Driver, shooterModel), gang);
        Ped shooter = Arm(veh.CreatePedOnSeat(VehicleSeat.Passenger, shooterModel), gang);
        Vector3 to = target.Position;
        if (driver != null)
            Function.Call(Hash.TASK_VEHICLE_DRIVE_TO_COORD_LONGRANGE, driver.Handle, veh.Handle,
                to.X, to.Y, to.Z, 15f, 786603, 3f);
        if (shooter != null)
            Function.Call(Hash.TASK_DRIVE_BY, shooter.Handle, target.Handle, 0, 0f, 0f, 0f, 60f, 70, true,
                unchecked((int)0xC6EE6B4C));
        car.MarkAsNoLongerNeeded();
        shooterModel.MarkAsNoLongerNeeded();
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
