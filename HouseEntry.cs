using System;
using GTA;
using GTA.Math;
using GTA.Native;

// Walk into the glowing circle at a trap house to go inside. Same circle inside to leave
public class HouseEntry : Script
{
    // 0-2 trap houses, 3 your crib, 4 Ballas house, 5 Vagos house
    private static readonly string[] Names =
        { "Trap door", "Trap door", "Trap door", "Your crib", "Ballas house", "Vagos house" };
    private static readonly Vector3[] Doors =
    {
        new Vector3(-124f, -1585f, 34f), new Vector3(-4f, -1450f, 30.5f), new Vector3(66f, -1880f, 22.5f),
        new Vector3(-14f, -1447f, 30.7f), new Vector3(118f, -1921f, 21.3f), new Vector3(335f, -2019f, 22.4f)
    };
    // Borrowed story rooms: Trevor's trailer, Lester's, Floyd's, Franklin's aunt's house
    private static readonly Vector3[] Rooms =
    {
        new Vector3(1973f, 3816f, 33.4f), new Vector3(1273.9f, -1719.3f, 54.8f), new Vector3(-1150f, -1520.7f, 10.6f),
        new Vector3(-12.5f, -1436f, 31.1f), new Vector3(-1150f, -1520.7f, 10.6f), new Vector3(1273.9f, -1719.3f, 54.8f)
    };

    private readonly Blip[] blips = new Blip[6];
    private readonly System.Collections.Generic.List<Ped> opps = new System.Collections.Generic.List<Ped>();
    private readonly int[] cleared = new int[6];   // when the opps can be back
    private int popAt;
    private bool popped;
    private Vector3 street;
    private int inside = -1, hold;
    private bool mustStepOff;

    public HouseEntry()
    {
        for (int i = 0; i < 6; i++)
        {
            blips[i] = World.CreateBlip(Doors[i]);
            blips[i].Color = i == 3 ? BlipColor.Green : i > 3 ? BlipColor.Red : BlipColor.Yellow;
            blips[i].Scale = 0.7f;
            blips[i].Name = Names[i];
        }
        Tick += OnTick;
        Aborted += (s, e) => { foreach (Blip b in blips) b.Delete(); Clear(); };
        Interval = 0;
    }

    private void OnTick(object sender, EventArgs e)
    {
        Ped me = Game.Player.Character;
        if (me == null || !me.Exists()) return;
        if (me.IsDead) { inside = -1; hold = 0; Clear(); return; }
        // Something else moved you out of the room
        if (inside >= 0 && me.Position.DistanceTo(Rooms[inside]) > 60f) { inside = -1; Clear(); }
        Watch(me);

        int at = -1;
        for (int i = 0; i < 6; i++)
        {
            Vector3 spot = inside < 0 ? Doors[i] : Rooms[i];
            if (inside >= 0 && i != inside) continue;
            if (me.Position.DistanceTo(spot) < 30f) Circle(spot);
            if (me.Position.DistanceTo2D(spot) < 1.3f && Math.Abs(me.Position.Z - spot.Z) < 2.5f) at = i;
        }

        if (at < 0) { mustStepOff = false; hold = 0; return; }
        if (mustStepOff || me.IsInVehicle()) return;
        if (Game.Player.WantedLevel > 0 && inside < 0) { Say("Lose the cops first"); return; }

        if (hold == 0) hold = Game.GameTime;
        Say(inside < 0 ? "Going in..." : "Heading out...");
        if (Game.GameTime - hold < 1500) return;
        hold = 0;
        mustStepOff = true;

        if (inside < 0)
        {
            street = me.Position;
            inside = at;
            Move(me, Rooms[at]);
            if (at > 3) Seat(at);
        }
        else
        {
            inside = -1;
            Clear();
            Move(me, street);
        }
    }

    // Opps posted up, sitting on the floor
    private void Seat(int house)
    {
        Clear();
        if (Game.GameTime < cleared[house]) { Say("Nobody home right now"); return; }

        var model = new Model(house == 4 ? "g_m_y_ballaorig_01" : "g_m_y_mexgoon_01");
        if (!model.Request(3000)) return;
        int group = World.AddRelationshipGroup(house == 4 ? "GL_1" : "GL_2").Hash;
        Vector3[] seats = { new Vector3(2f, 0.5f, 0f), new Vector3(-1.5f, 1.5f, 0f), new Vector3(0.5f, -2f, 0f) };
        string[] acts = { "WORLD_HUMAN_PICNIC", "WORLD_HUMAN_SMOKING", "WORLD_HUMAN_PICNIC" };

        for (int i = 0; i < 3; i++)
        {
            Ped p = World.CreatePed(model, Rooms[house] + seats[i] - new Vector3(0f, 0f, 1f));
            if (p == null) continue;
            Function.Call(Hash.SET_PED_RELATIONSHIP_GROUP_HASH, p.Handle, group);
            Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, p.Handle, true);
            Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE, p.Handle, acts[i], 0, true);
            opps.Add(p);
        }
        model.MarkAsNoLongerNeeded();
        popped = false;
        popAt = Game.GameTime + 4000;
    }

    // You get a few seconds before they reach. Aiming or shooting starts it early
    private void Watch(Ped me)
    {
        if (inside < 4 || opps.Count == 0) return;
        if (!opps.Exists(p => p.Exists() && p.IsAlive))
        {
            cleared[inside] = Game.GameTime + 300000;
            opps.Clear();
            GTA.UI.Screen.ShowSubtitle("House cleared. Get out of there", 3000);
            return;
        }
        if (popped) return;
        if (Game.GameTime < popAt && !Function.Call<bool>(Hash.IS_PLAYER_FREE_AIMING, Game.Player.Handle) &&
            !Function.Call<bool>(Hash.IS_PED_SHOOTING, me.Handle)) return;

        popped = true;
        foreach (Ped p in opps)
        {
            if (!p.Exists() || p.IsDead) continue;
            Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, p.Handle, false);
            p.Task.ClearAll();
            p.Weapons.Give(WeaponHash.Pistol, 60, true, true);
            Function.Call(Hash.TASK_COMBAT_PED, p.Handle, me.Handle, 0, 16);
        }
    }

    private void Clear()
    {
        foreach (Ped p in opps) if (p.Exists()) p.Delete();
        opps.Clear();
    }

    // Fade out, load the place, then drop you in so you don't fall through the floor
    private static void Move(Ped me, Vector3 to)
    {
        GTA.UI.Screen.FadeOut(500);
        Wait(700);
        me.IsPositionFrozen = true;
        Function.Call(Hash.REQUEST_COLLISION_AT_COORD, to.X, to.Y, to.Z);
        me.Position = to - new Vector3(0f, 0f, 1f);
        for (int i = 0; i < 40 && !Function.Call<bool>(Hash.HAS_COLLISION_LOADED_AROUND_ENTITY, me.Handle); i++)
            Wait(100);
        Wait(500);
        me.IsPositionFrozen = false;
        GTA.UI.Screen.FadeIn(500);
    }

    private static void Circle(Vector3 at)
    {
        Function.Call(Hash.DRAW_MARKER, 1, at.X, at.Y, at.Z - 1f, 0f, 0f, 0f, 0f, 0f, 0f,
            1.4f, 1.4f, 0.5f, 255, 200, 0, 140, false, false, 2, false, 0, 0, false);
    }

    private static void Say(string text) { GTA.UI.Screen.ShowSubtitle(text, 300); }
}
