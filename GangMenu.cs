using System;
using System.Collections.Generic;
using System.IO;
using GTA;
using GTA.Math;
using GTA.Native;

// Touch menu: backup, drive-by crew, dog, emotes, outfits, crouch
public class GangMenu : Script
{
    private static readonly string[] Items =
    {
        "Call backup", "Request drive-by crew", "Auto backup on/off", "Send homies home",
        "Spawn dog", "Dog sit / follow", "Smoke", "Drink", "Lean", "Lay down", "Stop emote",
        "Crouch on/off", "Change shirt", "Change pants", "Change shoes", "Change mask",
        "Save outfit", "Load outfit", "Close menu"
    };
    private static readonly Vector3 Spot = new Vector3(-145f, -1605f, 35f);   // purple dot on your block

    private readonly List<Ped> homies = new List<Ped>();
    private readonly Blip blip;
    private Ped dog;
    private bool open, autoBackup, dogSits, crouched, inSpot;
    private int index, nextAuto;

    public GangMenu()
    {
        blip = World.CreateBlip(Spot);
        blip.Color = BlipColor.Purple;
        Tick += OnTick;
        Aborted += (s, e) =>
        {
            blip.Delete();
            SendHome();
            if (dog != null && dog.Exists()) dog.MarkAsNoLongerNeeded();
        };
        Interval = 0;
    }

    private void OnTick(object sender, EventArgs e)
    {
        Ped me = Game.Player.Character;
        if (me == null || !me.Exists() || me.IsDead) { open = false; return; }
        homies.RemoveAll(h => !h.Exists() || h.IsDead);

        bool here = !me.IsInVehicle() && me.Position.DistanceTo2D(Spot) < 7f;
        if (here && !inSpot) open = true;
        inSpot = here;

        if (autoBackup && me.IsInCombat && Game.GameTime > nextAuto)
        {
            nextAuto = Game.GameTime + 60000;
            Backup(me);
        }
        if (open) Menu(me);
    }

    // Run button moves down the list, jump button picks
    private void Menu(Ped me)
    {
        const int Sprint = 21, Jump = 22;
        Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, Sprint, true);
        Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, Jump, true);
        if (Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, Sprint))
            index = (index + 1) % Items.Length;

        Function.Call(Hash.DRAW_RECT, 0.5f, 0.2f, 0.28f, 0.14f, 0, 0, 0, 190);
        Text("RUN = next    JUMP = pick", 0.14f, 0.28f);
        Text(Items[index], 0.18f, 0.55f);
        Text((index + 1) + " / " + Items.Length, 0.235f, 0.28f);

        if (Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, Jump)) Pick(me);
    }

    private void Pick(Ped me)
    {
        switch (Items[index])
        {
            case "Call backup": Backup(me); break;
            case "Request drive-by crew": DriveByCrew(me); break;
            case "Auto backup on/off": autoBackup = !autoBackup; Say("Auto backup " + (autoBackup ? "on" : "off")); break;
            case "Send homies home": SendHome(); break;
            case "Spawn dog": SpawnDog(me); break;
            case "Dog sit / follow": DogToggle(me); break;
            case "Smoke": Emote(me, "WORLD_HUMAN_SMOKING"); break;
            case "Drink": Emote(me, "WORLD_HUMAN_DRINKING"); break;
            case "Lean": Emote(me, "WORLD_HUMAN_LEANING"); break;
            case "Lay down": Emote(me, "WORLD_HUMAN_SUNBATHE_BACK"); break;
            case "Stop emote": me.Task.ClearAll(); break;
            case "Crouch on/off": Crouch(me); break;
            case "Change shirt": Next(me, 11); break;
            case "Change pants": Next(me, 4); break;
            case "Change shoes": Next(me, 6); break;
            case "Change mask": Next(me, 1); break;
            case "Save outfit": SaveOutfit(me); break;
            case "Load outfit": LoadOutfit(me); break;
            case "Close menu": open = false; break;
        }
    }

    private Ped Homie(Vector3 at)
    {
        var model = new Model("g_m_y_famca_01");
        if (!model.Request(2000)) return null;
        Ped p = World.CreatePed(model, at);
        model.MarkAsNoLongerNeeded();
        if (p == null) return null;
        int group = World.AddRelationshipGroup("GL_0").Hash;   // same side as GangLife
        Function.Call(Hash.SET_PED_RELATIONSHIP_GROUP_HASH, p.Handle, group);
        p.Weapons.Give(WeaponHash.MicroSMG, 200, false, true);
        Function.Call(Hash.SET_CAN_ATTACK_FRIENDLY, p.Handle, false, false);
        homies.Add(p);
        return p;
    }

    private void Join(Ped me, Ped p)
    {
        int squad = Function.Call<int>(Hash.GET_PED_GROUP_INDEX, me.Handle);
        Function.Call(Hash.SET_PED_AS_GROUP_LEADER, me.Handle, squad);
        Function.Call(Hash.SET_PED_AS_GROUP_MEMBER, p.Handle, squad);
    }

    private void Backup(Ped me)
    {
        for (int i = 0; i < 2 && homies.Count < 6; i++)
        {
            Ped p = Homie(World.GetNextPositionOnSidewalk(me.Position.Around(12f)));
            if (p != null) Join(me, p);
        }
        Say("Backup is here");
    }

    private void DriveByCrew(Ped me)
    {
        if (homies.Count > 3) { Say("Send some homies home first"); return; }
        var car = new Model("buccaneer");
        if (!car.Request(2000)) return;
        Vehicle v = World.CreateVehicle(car, World.GetNextPositionOnStreet(me.Position.Around(40f), true));
        car.MarkAsNoLongerNeeded();
        if (v == null) return;

        for (int i = 0; i < 3; i++)
        {
            Ped p = Homie(v.Position + new Vector3(0f, 0f, 2f));
            if (p == null) continue;
            Function.Call(Hash.SET_PED_INTO_VEHICLE, p.Handle, v.Handle, i - 1);
            if (i == 0)
                Function.Call(Hash.TASK_VEHICLE_DRIVE_TO_COORD_LONGRANGE, p.Handle, v.Handle,
                    me.Position.X, me.Position.Y, me.Position.Z, 15f, 786603, 8f);
            Join(me, p);
        }
        v.MarkAsNoLongerNeeded();
        Say("Crew is on the way");
    }

    private void SendHome()
    {
        foreach (Ped p in homies)
            if (p.Exists())
            {
                Function.Call(Hash.REMOVE_PED_FROM_GROUP, p.Handle);
                p.MarkAsNoLongerNeeded();
            }
        homies.Clear();
    }

    private void SpawnDog(Ped me)
    {
        if (dog != null && dog.Exists() && !dog.IsDead) { Say("Your dog is already out"); return; }
        var model = new Model("a_c_rottweiler");
        if (!model.Request(2000)) return;
        dog = World.CreatePed(model, me.Position + me.ForwardVector * 2f);
        model.MarkAsNoLongerNeeded();
        dogSits = true;
        DogToggle(me);
    }

    private void DogToggle(Ped me)
    {
        if (dog == null || !dog.Exists() || dog.IsDead) { Say("Spawn your dog first"); return; }
        dogSits = !dogSits;
        dog.Task.ClearAll();
        if (dogSits) Emote(dog, "WORLD_DOG_SITTING_ROTTWEILER");
        else Function.Call(Hash.TASK_FOLLOW_TO_OFFSET_OF_ENTITY, dog.Handle, me.Handle,
            1f, -1f, 0f, 5f, -1, 1.5f, true);
    }

    private static void Emote(Ped p, string name)
    {
        if (p.IsInVehicle()) return;
        Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE, p.Handle, name, 0, true);
    }

    private void Crouch(Ped me)
    {
        crouched = !crouched;
        const string set = "move_ped_crouched";
        if (!crouched) { Function.Call(Hash.RESET_PED_MOVEMENT_CLIPSET, me.Handle, 0.3f); return; }
        Function.Call(Hash.REQUEST_ANIM_SET, set);
        for (int i = 0; i < 100 && !Function.Call<bool>(Hash.HAS_ANIM_SET_LOADED, set); i++) Wait(10);
        Function.Call(Hash.SET_PED_MOVEMENT_CLIPSET, me.Handle, set, 0.3f);
    }

    // Slots: 1 mask, 4 pants, 6 shoes, 11 top
    private static void Next(Ped me, int slot)
    {
        int count = Function.Call<int>(Hash.GET_NUMBER_OF_PED_DRAWABLE_VARIATIONS, me.Handle, slot);
        if (count < 2) { Say("Nothing else to wear there"); return; }
        int now = Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, me.Handle, slot);
        Function.Call(Hash.SET_PED_COMPONENT_VARIATION, me.Handle, slot, (now + 1) % count, 0, 0);
    }

    private string OutfitPath() { return Path.Combine(BaseDirectory, "gang-outfit.txt"); }

    private void SaveOutfit(Ped me)
    {
        var parts = new string[12];
        for (int i = 0; i < 12; i++)
            parts[i] = Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, me.Handle, i) + ":" +
                       Function.Call<int>(Hash.GET_PED_TEXTURE_VARIATION, me.Handle, i);
        try { File.WriteAllText(OutfitPath(), me.Model.Hash + "," + string.Join(",", parts)); Say("Outfit saved"); }
        catch { Say("Could not save"); }
    }

    private void LoadOutfit(Ped me)
    {
        try
        {
            string[] data = File.ReadAllText(OutfitPath()).Split(',');
            if (int.Parse(data[0]) != me.Model.Hash) { Say("That outfit is for another character"); return; }
            for (int i = 0; i < 12; i++)
            {
                string[] pair = data[i + 1].Split(':');
                Function.Call(Hash.SET_PED_COMPONENT_VARIATION, me.Handle, i,
                    int.Parse(pair[0]), int.Parse(pair[1]), 0);
            }
        }
        catch { Say("No saved outfit yet"); }
    }

    private static void Text(string text, float y, float scale)
    {
        Function.Call(Hash.SET_TEXT_FONT, 4);
        Function.Call(Hash.SET_TEXT_SCALE, scale, scale);
        Function.Call(Hash.SET_TEXT_COLOUR, 255, 255, 255, 255);
        Function.Call(Hash.SET_TEXT_CENTRE, true);
        Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
        Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, text);
        Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, 0.5f, y);
    }

    private static void Say(string text) { GTA.UI.Screen.ShowSubtitle(text, 2000); }
}
