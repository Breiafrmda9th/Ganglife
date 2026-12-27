using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

// Story mode heists: bank, jewellery store, armoured truck, drug stash
public class Heists : Script
{
    private readonly Vector3 bank = new Vector3(148f, -1041f, 29.4f);
    private readonly Vector3 jewels = new Vector3(-622f, -231f, 38f);
    private readonly Vector3 stash = new Vector3(85f, -1955f, 21f);

    private readonly Blip bankBlip, jewelBlip, stashBlip;
    private readonly List<Ped> guards = new List<Ped>();
    private Vehicle truck;
    private Ped trucker;
    private Blip truckBlip;

    private int progress, loot, nextBank, nextJewels, nextStash, nextTruck = -1;

    public Heists()
    {
        bankBlip = Marker(bank, BlipColor.Green);
        jewelBlip = Marker(jewels, BlipColor.Blue);
        stashBlip = Marker(stash, BlipColor.Red);
        Tick += OnTick;
        Aborted += (s, e) =>
        {
            bankBlip.Delete();
            jewelBlip.Delete();
            stashBlip.Delete();
            ClearTruck();
            ClearGuards();
        };
        Interval = 500;
    }

    private void OnTick(object sender, EventArgs e)
    {
        Ped me = Game.Player.Character;
        if (me == null || !me.Exists()) return;
        if (me.IsDead || Function.Call<bool>(Hash.IS_PLAYER_BEING_ARRESTED, Game.Player.Handle, true))
        {
            loot = 0;
            progress = 0;
            return;
        }
        if (nextTruck < 0) nextTruck = Game.GameTime + 60000;

        // Carrying loot: lose the cops to get paid
        if (loot > 0)
        {
            if (Game.Player.WantedLevel > 0) return;
            Wallet.Money += loot;
            Say("Heist paid: $" + loot);
            loot = 0;
            return;
        }

        bool busy = Store(me, bank, ref nextBank, 15000, 4, 12000);
        busy |= Store(me, jewels, ref nextJewels, 10000, 3, 8000);
        busy |= Stash(me);
        busy |= Truck(me);
        if (!busy) progress = 0;
    }

    // Stand inside and aim until the bar fills
    private bool Store(Ped me, Vector3 at, ref int next, int pay, int stars, int time)
    {
        if (Game.GameTime < next || me.Position.DistanceTo(at) > 9f) return false;
        if (!Function.Call<bool>(Hash.IS_PLAYER_FREE_AIMING, Game.Player.Handle)) return false;
        if (!Hold(time)) return true;

        next = Game.GameTime + 900000;
        Take(pay, stars);
        return true;
    }

    // Take out the guards, then stand on the stash
    private bool Stash(Ped me)
    {
        float far = me.Position.DistanceTo(stash);
        if (far > 120f) { ClearGuards(); return false; }
        if (Game.GameTime < nextStash) return false;

        if (guards.Count == 0 && far < 60f)
        {
            var model = new Model("g_m_y_ballaorig_01");
            if (!model.Request(1500)) return false;
            for (int i = 0; i < 4; i++)
            {
                Ped p = World.CreatePed(model, stash + new Vector3(i * 2f - 3f, 2f, 0f));
                if (p == null) continue;
                p.Weapons.Give(WeaponHash.Pistol, 60, true, true);
                Function.Call(Hash.TASK_COMBAT_PED, p.Handle, me.Handle, 0, 16);
                guards.Add(p);
            }
            model.MarkAsNoLongerNeeded();
        }

        if (guards.Count == 0 || far > 4f) return false;
        if (guards.Exists(g => g.Exists() && !g.IsDead)) { Say("Clear the guards first"); return false; }
        if (!Hold(5000)) return true;

        nextStash = Game.GameTime + 600000;
        ClearGuards();
        Take(5000, 2);
        return true;
    }

    // An armoured truck drives around. Stop it, get out and stand at the back
    private bool Truck(Ped me)
    {
        if (truck == null)
        {
            if (Game.GameTime < nextTruck) return false;
            nextTruck = Game.GameTime + 30000;

            var model = new Model("stockade");
            var guard = new Model("s_m_m_armoured_01");
            if (!model.Request(1500) || !guard.Request(1500)) return false;

            truck = World.CreateVehicle(model, World.GetNextPositionOnStreet(me.Position.Around(150f), true));
            if (truck == null) return false;
            trucker = truck.CreatePedOnSeat(VehicleSeat.Driver, guard);
            if (trucker != null)
                Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, trucker.Handle, truck.Handle, 12f, 786603);

            truckBlip = truck.AddBlip();
            truckBlip.Color = BlipColor.Yellow;
            model.MarkAsNoLongerNeeded();
            guard.MarkAsNoLongerNeeded();
            Say("Armoured truck spotted (yellow)");
            return false;
        }

        if (!truck.Exists() || me.Position.DistanceTo(truck.Position) > 500f)
        {
            ClearTruck();
            return false;
        }

        Vector3 back = truck.Position - truck.ForwardVector * 4f;
        if (me.IsInVehicle() || truck.Speed > 1f || me.Position.DistanceTo(back) > 3f) return false;
        if (!Hold(6000)) return true;

        ClearTruck();
        nextTruck = Game.GameTime + 600000;
        Take(8000, 3);
        return true;
    }

    private bool Hold(int time)
    {
        progress += Interval;
        Say("Grabbing: " + Math.Min(100, progress * 100 / time) + "%");
        return progress >= time;
    }

    private void Take(int pay, int stars)
    {
        loot = pay;
        progress = 0;
        Function.Call(Hash.SET_PLAYER_WANTED_LEVEL, Game.Player.Handle, stars, false);
        Function.Call(Hash.SET_PLAYER_WANTED_LEVEL_NOW, Game.Player.Handle, false);
        Say("Lose the cops to keep the loot");
    }

    private void ClearGuards()
    {
        foreach (Ped g in guards)
            if (g.Exists()) g.MarkAsNoLongerNeeded();
        guards.Clear();
    }

    private void ClearTruck()
    {
        if (truckBlip != null) truckBlip.Delete();
        if (trucker != null && trucker.Exists()) trucker.MarkAsNoLongerNeeded();
        if (truck != null && truck.Exists()) truck.MarkAsNoLongerNeeded();
        truckBlip = null;
        trucker = null;
        truck = null;
    }

    private static Blip Marker(Vector3 at, BlipColor color)
    {
        Blip blip = World.CreateBlip(at);
        blip.Color = color;
        return blip;
    }

    private static void Say(string text) { GTA.UI.Screen.ShowSubtitle(text, 1500); }
}
