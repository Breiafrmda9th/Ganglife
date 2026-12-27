using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

// Get-backs, burner texts, witnesses, hot guns and homie upgrades
public class StreetRules : Script
{
    private static readonly string[] Gangs = { "Families", "Ballas", "Vagos", "Marabunta", "Lost MC", "Aztecas", "Koreans" };
    private static readonly string[] Models =
        { "g_m_y_famca_01", "g_m_y_ballaorig_01", "g_m_y_mexgoon_01", "g_m_y_salvagoon_01",
          "g_m_y_lost_01", "g_m_y_azteca_01", "g_m_y_korean_01" };

    private readonly Random rng = new Random();
    private readonly List<Ped> homies = new List<Ped>();
    private readonly HashSet<int> bodies = new HashSet<int>();
    private readonly Dictionary<int, int> kills = new Dictionary<int, int>();   // homie handle, bodies
    private readonly HashSet<uint> hot = new HashSet<uint>();

    private int backGang, backLeft, backCount;      // get-back
    private bool lowMorale;
    private int knownBy, knownCar, knownMask, payAt;   // witnesses
    private int nextThink, nextText, reviveHold;
    private bool heatAdded;

    public StreetRules()
    {
        Tick += OnTick;
        Interval = 500;
    }

    private void OnTick(object sender, EventArgs e)
    {
        Ped me = Game.Player.Character;
        if (me == null || !me.Exists() || me.IsDead) return;

        Track(me);
        Kills(me);
        GetBack();
        Witness(me);
        HotGuns(me);
        Revive(me);
        WindowShots(me);
        Chatter();
    }

    private static int GangOf(Ped p)
    {
        for (int i = 0; i < Models.Length; i++)
            if (p.Model == new Model(Models[i])) return i;
        return -1;
    }

    private static void Text(string message) { GTA.UI.Notification.Show("Burner: " + message); }

    // Remember who rolls with you. A homie dropping starts a get-back
    private void Track(Ped me)
    {
        int group = Function.Call<int>(Hash.GET_PED_GROUP_INDEX, me.Handle);
        foreach (Ped p in World.GetNearbyPeds(me, 30f))
            if (p.Exists() && p.IsAlive && !homies.Contains(p) && GangOf(p) == 0 &&
                Function.Call<bool>(Hash.IS_PED_GROUP_MEMBER, p.Handle, group))
            {
                homies.Add(p);
                if (lowMorale) p.Accuracy = 10;
            }

        homies.RemoveAll(h => !h.Exists() || h.Position.DistanceTo(me.Position) > 200f);
        foreach (Ped h in homies)
        {
            if (!h.IsDead || !bodies.Add(h.Handle)) continue;
            int source = Function.Call<int>(Hash.GET_PED_SOURCE_OF_DEATH, h.Handle);
            foreach (Ped p in World.GetNearbyPeds(me, 100f))
                if (p.Exists() && p.Handle == source && GangOf(p) > 0)
                {
                    backGang = GangOf(p);
                    backLeft = 300000;
                    backCount = 0;
                    Text("They got one of ours. Slide on the " + Gangs[backGang] + ", you got 5 minutes");
                }
        }
    }

    // Who dropped who: counts for get-backs, promotions, witnesses and hot guns
    private void Kills(Ped me)
    {
        foreach (Ped p in World.GetNearbyPeds(me, 80f))
        {
            if (!p.Exists() || !p.IsDead || bodies.Contains(p.Handle)) continue;
            int gang = GangOf(p);
            if (gang < 1) continue;

            int source = Function.Call<int>(Hash.GET_PED_SOURCE_OF_DEATH, p.Handle);
            Ped homie = homies.Find(h => h.Exists() && h.Handle == source);
            bool mine = source == me.Handle;
            if (!mine && homie == null) continue;
            bodies.Add(p.Handle);

            if (backLeft > 0 && gang == backGang) backCount++;
            if (homie != null) Promote(homie);
            if (mine && me.Weapons.Current.Hash != WeaponHash.Unarmed)
                hot.Add((uint)me.Weapons.Current.Hash);
            if (mine) Seen(me, p, gang);
        }
    }

    private void Promote(Ped homie)
    {
        int count;
        kills.TryGetValue(homie.Handle, out count);
        kills[homie.Handle] = ++count;
        if (count != 2 && count != 4) return;

        homie.MaxHealth = count == 2 ? 300 : 400;
        homie.Health = homie.MaxHealth;
        homie.Accuracy = count == 2 ? 45 : 70;
        Text("Your boy moved up to " + (count == 2 ? "Stepper" : "Enforcer"));
    }

    private void GetBack()
    {
        if (backLeft <= 0) return;
        if (backCount >= 2)
        {
            backLeft = 0;
            lowMorale = false;
            foreach (Ped h in homies) if (h.Exists()) h.Accuracy = 40;
            Game.Player.Money += 1000;
            Text("Get-back done. The block proud");
            return;
        }
        backLeft -= Interval;
        if (backLeft > 0) return;
        lowMorale = true;
        foreach (Ped h in homies) if (h.Exists()) h.Accuracy = 10;
        Text("You never slid. Homies feeling low, they shooting sloppy");
    }

    // A living rival nearby remembers your car or your mask
    private void Seen(Ped me, Ped victim, int gang)
    {
        foreach (Ped p in World.GetNearbyPeds(victim, 40f))
        {
            if (!p.Exists() || p.IsDead || GangOf(p) != gang) continue;
            knownBy = gang;
            knownCar = me.IsInVehicle() ? me.CurrentVehicle.Model.Hash : 0;
            knownMask = Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, me.Handle, 1);
            payAt = Game.GameTime + 90000;
            Text("Word is the " + Gangs[gang] + " saw you. Switch your car or mask");
            return;
        }
    }

    private void Witness(Ped me)
    {
        if (payAt == 0 || Game.GameTime < payAt) return;
        int car = me.IsInVehicle() ? me.CurrentVehicle.Model.Hash : 0;
        int mask = Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, me.Handle, 1);

        // A different mask, or a different car than the one they saw, loses them
        if (mask != knownMask || (knownCar != 0 && car != knownCar))
        {
            payAt = 0;
            Text("They lost your trail");
            return;
        }
        payAt = 0;

        var model = new Model(Models[knownBy]);
        if (!model.Request(1500)) return;
        for (int i = 0; i < 2; i++)
        {
            Ped p = World.CreatePed(model, World.GetNextPositionOnSidewalk(me.Position.Around(30f)));
            if (p == null) continue;
            p.Weapons.Give(WeaponHash.MicroSMG, 120, true, true);
            Function.Call(Hash.TASK_COMBAT_PED, p.Handle, me.Handle, 0, 16);
            p.MarkAsNoLongerNeeded();
        }
        model.MarkAsNoLongerNeeded();
        Text("Get down, the " + Gangs[knownBy] + " found you");
    }

    // Holding a gun with a body on it while wanted brings an extra star
    private void HotGuns(Ped me)
    {
        hot.RemoveWhere(g => !Function.Call<bool>(Hash.HAS_PED_GOT_WEAPON, me.Handle, g, false));
        if (Game.Player.WantedLevel == 0) { heatAdded = false; return; }
        if (heatAdded || !hot.Contains((uint)me.Weapons.Current.Hash)) return;
        heatAdded = true;
        Game.Player.WantedLevel = Math.Min(5, Game.Player.WantedLevel + 1);
        Text("That gun is hot. Stash it at the crib");
    }

    // Stand over a downed homie to get him up
    private void Revive(Ped me)
    {
        Ped down = homies.Find(h => h.Exists() && h.IsDead && h.Position.DistanceTo(me.Position) < 2.5f);
        if (down == null || me.IsInVehicle()) { reviveHold = 0; return; }

        reviveHold += Interval;
        GTA.UI.Screen.ShowSubtitle("Getting him up...", 600);
        if (reviveHold < 4000) return;
        reviveHold = 0;

        Function.Call(Hash.RESURRECT_PED, down.Handle);
        Function.Call(Hash.REVIVE_INJURED_PED, down.Handle);
        down.Health = 200;
        down.Task.ClearAllImmediately();
        Function.Call(Hash.SET_PED_AS_GROUP_MEMBER, down.Handle,
            Function.Call<int>(Hash.GET_PED_GROUP_INDEX, me.Handle));
        down.Weapons.Give(WeaponHash.MicroSMG, 90, true, true);
        bodies.Remove(down.Handle);
        Text("He back up");
    }

    // Homies riding with you shoot out the window at whoever is on you
    private void WindowShots(Ped me)
    {
        if (!me.IsInVehicle()) return;
        Ped enemy = null;
        foreach (Ped p in World.GetNearbyPeds(me, 40f))
            if (p.Exists() && p.IsAlive && GangOf(p) > 0 &&
                Function.Call<bool>(Hash.IS_PED_IN_COMBAT, p.Handle, me.Handle)) { enemy = p; break; }
        if (enemy == null) return;

        foreach (Ped h in homies)
        {
            if (!h.Exists() || h.IsDead || !h.IsInVehicle(me.CurrentVehicle) || h == me.CurrentVehicle.Driver) continue;
            if (h.IsInCombat) continue;
            h.Weapons.Give(WeaponHash.MicroSMG, 120, true, true);
            Function.Call(Hash.TASK_DRIVE_BY, h.Handle, enemy.Handle, 0, 0f, 0f, 0f, 60f, 70, true,
                unchecked((int)0xC6EE6B4C));
        }
    }

    // Random word from the block every few minutes
    private void Chatter()
    {
        if (nextText == 0) nextText = Game.GameTime + 120000;
        if (Game.GameTime < nextText) return;
        nextText = Game.GameTime + rng.Next(180000, 360000);

        string[] news =
        {
            "Tinted sedan been creeping past the block twice", "Cops posted up near Grove, stay low",
            "Vagos deep on they side today", "Ballas talking reckless about you", "Homies at the crib, come through"
        };
        Text(news[rng.Next(news.Length)]);
    }
}
