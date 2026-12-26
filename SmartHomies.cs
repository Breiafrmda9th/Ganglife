using System;
using System.Collections.Generic;
using System.IO;
using GTA;
using GTA.Math;
using GTA.Native;

// Homies ride with you, cover you, take your guns, call help and react
public class SmartHomies : Script
{
    private readonly Random rng = new Random();
    private readonly List<Ped> squad = new List<Ped>();
    private int nextThink, nextLine, nextCall, level = -1;

    public SmartHomies()
    {
        Tick += OnTick;
        Interval = 0;
    }

    private void OnTick(object sender, EventArgs e)
    {
        Ped me = Game.Player.Character;
        if (me == null || !me.Exists() || me.IsDead) return;

        GiveGun(me);

        if (Game.GameTime < nextThink) return;
        nextThink = Game.GameTime + 700;

        Fallen();
        Gather(me);
        Cover(me);
        Ride(me);
        Help(me);
        Promotion();
    }

    // Anyone in your group counts, whichever script recruited him
    private void Gather(Ped me)
    {
        int group = Function.Call<int>(Hash.GET_PED_GROUP_INDEX, me.Handle);
        foreach (Ped p in World.GetNearbyPeds(me, 40f))
            if (p.Exists() && p.IsAlive && !squad.Contains(p) &&
                Function.Call<bool>(Hash.IS_PED_GROUP_MEMBER, p.Handle, group))
                squad.Add(p);

        squad.RemoveAll(p => !p.Exists() ||
            !Function.Call<bool>(Hash.IS_PED_GROUP_MEMBER, p.Handle, group));
    }

    private void Fallen()
    {
        if (squad.RemoveAll(p => p.Exists() && p.IsDead) == 0) return;
        nextLine = 0;
        Talk("Man down! They got one of ours!", "Nah, not the homie!", "Somebody gonna pay for that!");
    }

    // If someone is fighting you or a homie, the rest jump in
    private void Cover(Ped me)
    {
        if (squad.Count == 0) return;
        foreach (Ped enemy in World.GetNearbyPeds(me, 50f))
        {
            if (!enemy.Exists() || enemy.IsDead || squad.Contains(enemy)) continue;
            bool onUs = Function.Call<bool>(Hash.IS_PED_IN_COMBAT, enemy.Handle, me.Handle) ||
                        squad.Exists(h => Function.Call<bool>(Hash.IS_PED_IN_COMBAT, enemy.Handle, h.Handle));
            if (!onUs) continue;

            foreach (Ped h in squad)
                if (!h.IsInCombat)
                    Function.Call(Hash.TASK_COMBAT_PED, h.Handle, enemy.Handle, 0, 16);
            Talk("I got you, I got you!", "Watch your back!", "They on us!");
            return;
        }
    }

    // Homies left outside run to an empty seat
    private void Ride(Ped me)
    {
        if (!me.IsInVehicle()) return;
        Vehicle car = me.CurrentVehicle;
        int seats = Function.Call<int>(Hash.GET_VEHICLE_MAX_NUMBER_OF_PASSENGERS, car.Handle);
        int seat = 0;

        foreach (Ped h in squad)
        {
            if (h.IsInVehicle() || h.Position.DistanceTo(me.Position) > 25f) continue;
            while (seat < seats && !Function.Call<bool>(Hash.IS_VEHICLE_SEAT_FREE, car.Handle, seat)) seat++;
            if (seat >= seats) return;
            if (!Function.Call<bool>(Hash.GET_IS_TASK_ACTIVE, h.Handle, 160))   // 160 = getting in a car
                Function.Call(Hash.TASK_ENTER_VEHICLE, h.Handle, car.Handle, 10000, seat, 2f, 1, 0);
            seat++;
        }
    }

    // Stand by a homie and press JUMP to hand him your kind of gun
    private void GiveGun(Ped me)
    {
        if (me.IsInVehicle()) return;
        Ped near = squad.Find(h => h.Exists() && h.IsAlive && h.Position.DistanceTo(me.Position) < 2f);
        WeaponHash gun = me.Weapons.Current.Hash;
        if (near == null || gun == WeaponHash.Unarmed) return;

        Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 22, true);
        if (!Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 22)) return;

        int have = Function.Call<int>(Hash.GET_AMMO_IN_PED_WEAPON, me.Handle, (uint)gun);
        int share = Math.Min(60, have / 2);
        if (share <= 0) { Say("Not enough ammo to share"); return; }

        Function.Call(Hash.SET_PED_AMMO, me.Handle, (uint)gun, have - share);
        near.Weapons.Give(gun, share, true, true);
        nextLine = 0;
        Talk("Good looking out!", "Oh yeah, this one nice.", "Say less.");
    }

    // Low health: a homie calls another one over
    private void Help(Ped me)
    {
        if (me.Health > 140 || squad.Count == 0 || squad.Count >= 4 || Game.GameTime < nextCall) return;
        nextCall = Game.GameTime + 120000;

        var model = new Model("g_m_y_famca_01");
        if (!model.Request(2000)) return;
        Ped p = World.CreatePed(model, World.GetNextPositionOnSidewalk(me.Position.Around(25f)));
        model.MarkAsNoLongerNeeded();
        if (p == null) return;

        Function.Call(Hash.SET_PED_RELATIONSHIP_GROUP_HASH, p.Handle, World.AddRelationshipGroup("GL_0").Hash);
        Function.Call(Hash.SET_CAN_ATTACK_FRIENDLY, p.Handle, false, false);
        p.Weapons.Give(WeaponHash.Pistol, 90, true, true);
        Function.Call(Hash.SET_PED_AS_GROUP_MEMBER, p.Handle,
            Function.Call<int>(Hash.GET_PED_GROUP_INDEX, me.Handle));
        p.MarkAsNoLongerNeeded();
        nextLine = 0;
        Talk("You hit! I'm calling for help!", "Hold on, backup coming!");
    }

    // Cheers when your rep level from Extras goes up
    private void Promotion()
    {
        int now;
        try { now = int.Parse(File.ReadAllText(Path.Combine(BaseDirectory, "extras-rep.txt"))) / 100; }
        catch { return; }

        if (level >= 0 && now > level && squad.Count > 0)
        {
            nextLine = 0;
            Talk("You moving up! Level " + now + "!", "Big dog now! Level " + now + "!");
            foreach (Ped h in squad)
                if (!h.IsInCombat && !h.IsInVehicle())
                    Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE, h.Handle, "WORLD_HUMAN_CHEERING", 0, true);
        }
        level = now;
    }

    private void Talk(params string[] lines)
    {
        if (Game.GameTime < nextLine) return;
        nextLine = Game.GameTime + 8000;
        Say("Homie: " + lines[rng.Next(lines.Length)]);
    }

    private static void Say(string text) { GTA.UI.Screen.ShowSubtitle(text, 2500); }
}
