using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

// Gangs only: hangouts, beef and drive-bys. No HUD, nothing drawn on screen.
public class GangLife : Script
{
    const int MaxPeds = 10;                 // kept low for a 6 GB phone
    readonly Random rng = new Random();
    readonly List<Ped> peds = new List<Ped>();
    readonly List<Vehicle> cars = new List<Vehicle>();
    readonly RelationshipGroup ballas, families;
    int nextEvent;

    public GangLife()
    {
        ballas = World.AddRelationshipGroup("GL_BALLAS");
        families = World.AddRelationshipGroup("GL_FAMILIES");
        ballas.SetRelationshipBetweenGroups(families, Relationship.Hate, true);
        nextEvent = Game.GameTime + 15000;
        Interval = 1000;
        Tick += OnTick;
        Aborted += (s, e) => Cleanup(true);
    }

    void OnTick(object sender, EventArgs e)
    {
        Cleanup(false);
        if (Game.GameTime < nextEvent) return;
        nextEvent = Game.GameTime + rng.Next(45000, 90000);

        Ped player = Game.Player.Character;
        if (player.IsInAir || peds.Count > MaxPeds - 4) return;

        switch (rng.Next(3))
        {
            case 0: Group(Spot(40f), rng.Next(2) == 0, 4); break;   // hanging out
            case 1:                                                 // beef
                Vector3 p = Spot(45f);
                Group(p, true, 3);
                Group(p + new Vector3(8f, 0f, 0f), false, 3);
                foreach (Ped g in peds)
                    if (g.Exists() && g.IsAlive) g.Task.FightAgainstHatedTargets(40f);
                break;
            default: DriveBy(player); break;
        }
    }

    Vector3 Spot(float distance)
    {
        double a = rng.NextDouble() * Math.PI * 2;
        Vector3 offset = new Vector3((float)Math.Cos(a), (float)Math.Sin(a), 0f) * distance;
        return World.GetNextPositionOnSidewalk(Game.Player.Character.Position + offset);
    }

    Ped Arm(Ped ped, bool isBallas)
    {
        if (ped == null) return null;
        ped.RelationshipGroup = isBallas ? ballas : families;
        ped.Weapons.Give(WeaponHash.Pistol, 60, false, true);
        peds.Add(ped);
        return ped;
    }

    static Model Load(string name)
    {
        Model m = new Model(name);
        return m.Request(1500) ? m : new Model(0);
    }

    void Group(Vector3 at, bool isBallas, int count)
    {
        Model m = Load(isBallas ? "g_m_y_ballaorig_01" : "g_m_y_famca_01");
        if (m.Hash == 0) return;
        for (int i = 0; i < count && peds.Count < MaxPeds; i++)
        {
            Vector3 p = at + new Vector3(rng.Next(-2, 3), rng.Next(-2, 3), 0f);
            Ped ped = Arm(World.CreatePed(m, p, rng.Next(360)), isBallas);
            if (ped != null) Function.Call(Hash.TASK_WANDER_IN_AREA, ped, at.X, at.Y, at.Z, 6f, 2f, 5f);
        }
        m.MarkAsNoLongerNeeded();
    }

    void DriveBy(Ped player)
    {
        // shooters go after a rival gang member if one is around, not after you
        Ped target = peds.Find(p => p.Exists() && p.IsAlive && p.RelationshipGroup == families);
        if (target == null)
        {
            Group(Spot(30f), false, 3);
            target = peds.Find(p => p.Exists() && p.IsAlive && p.RelationshipGroup == families);
        }
        Model car = Load("buccaneer");
        Model m = Load("g_m_y_ballaorig_01");
        if (target == null || car.Hash == 0 || m.Hash == 0) return;

        Vehicle veh = World.CreateVehicle(car, World.GetNextPositionOnStreet(target.Position + new Vector3(60f, 0f, 0f)));
        if (veh == null) return;
        cars.Add(veh);
        Ped driver = Arm(veh.CreatePedOnSeat(VehicleSeat.Driver, m), true);
        Ped shooter = Arm(veh.CreatePedOnSeat(VehicleSeat.Passenger, m), true);
        if (driver != null)
            Function.Call(Hash.TASK_VEHICLE_DRIVE_TO_COORD_LONGRANGE, driver, veh,
                target.Position.X, target.Position.Y, target.Position.Z, 15f, 786603, 5f);
        if (shooter != null)
            Function.Call(Hash.TASK_DRIVE_BY, shooter, target, 0, 0f, 0f, 0f, 60f, 70, true,
                unchecked((int)0xC6EE6B4C));
        car.MarkAsNoLongerNeeded();
        m.MarkAsNoLongerNeeded();
    }

    // hands far-away or dead peds and cars back to the game
    void Cleanup(bool all)
    {
        Vector3 me = Game.Player.Character.Position;
        peds.RemoveAll(p =>
        {
            if (!p.Exists()) return true;
            if (!all && p.IsAlive && p.Position.DistanceTo(me) < 120f) return false;
            p.MarkAsNoLongerNeeded();
            return true;
        });
        cars.RemoveAll(v =>
        {
            if (!v.Exists()) return true;
            if (!all && v.Position.DistanceTo(me) < 150f) return false;
            v.MarkAsNoLongerNeeded();
            return true;
        });
    }
}
