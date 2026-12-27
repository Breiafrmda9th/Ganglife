using System;
using System.IO;
using GTA;
using GTA.Math;
using GTA.Native;

// Hold COVER 1 sec for actions. Stores sell smokes, drinks, snacks and vests
public class Chill : Script
{
    private static readonly string[] Actions = { "Sit", "Lean", "Smoke", "Drink", "Phone", "Stop", "Close" };
    private static readonly string[] Goods = { "Smokes x5  $20", "Drink  $5", "Snack (heals)  $10", "Vest  $500", "Close" };
    private static readonly Vector3[] Stores = { new Vector3(25.7f, -1347f, 29.5f), new Vector3(-48f, -1757f, 29.4f) };

    private readonly Blip[] blips = new Blip[2];
    private int smokes, drinks, index, held;
    private bool menu, shop, inStore, acting, used;

    public Chill()
    {
        for (int i = 0; i < 2; i++)
        {
            blips[i] = World.CreateBlip(Stores[i]);
            blips[i].Sprite = BlipSprite.Store;
            blips[i].Scale = 0.8f;
            blips[i].Name = "Corner store";
        }
        try
        {
            string[] d = File.ReadAllText(FilePath()).Split(',');
            smokes = int.Parse(d[0]);
            drinks = int.Parse(d[1]);
        }
        catch { }
        Tick += OnTick;
        Aborted += (s, e) => { foreach (Blip b in blips) b.Delete(); };
        Interval = 0;
    }

    private void OnTick(object sender, EventArgs e)
    {
        Ped me = Game.Player.Character;
        if (me == null || !me.Exists() || me.IsDead || me.IsInVehicle()) { menu = shop = acting = false; return; }

        // Walking into a store opens the shop
        bool here = me.Position.DistanceTo(Stores[0]) < 6f || me.Position.DistanceTo(Stores[1]) < 6f;
        if (here && !inStore) { shop = true; menu = false; index = 0; }
        if (!here) shop = false;
        inStore = here;

        // Hold the cover button to open or close actions
        if (Function.Call<bool>(Hash.IS_CONTROL_PRESSED, 0, 44))
        {
            if (held == 0) held = Game.GameTime;
            if (!used && Game.GameTime - held > 1000) { used = true; menu = !menu; shop = false; index = 0; }
        }
        else { held = 0; used = false; }

        // Moving the stick gets you up
        if (acting && !menu &&
            (Math.Abs(Function.Call<float>(Hash.GET_CONTROL_NORMAL, 0, 30)) > 0.5f ||
             Math.Abs(Function.Call<float>(Hash.GET_CONTROL_NORMAL, 0, 31)) > 0.5f))
        {
            me.Task.ClearAll();
            acting = false;
        }

        if (!menu && !shop) return;

        string[] list = shop ? Goods : Actions;
        Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 21, true);
        Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 22, true);
        if (Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 21)) index = (index + 1) % list.Length;

        Function.Call(Hash.DRAW_RECT, 0.5f, 0.2f, 0.28f, 0.14f, 0, 0, 0, 190);
        Text("RUN = next    JUMP = pick", 0.14f, 0.28f);
        Text(list[index % list.Length], 0.175f, 0.55f);
        Text("Smokes: " + smokes + "   Drinks: " + drinks, 0.23f, 0.3f);

        if (!Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 22)) return;
        if (shop) Buy(me, index); else Act(me, Actions[index % Actions.Length]);
    }

    private void Buy(Ped me, int item)
    {
        if (item == 4) { shop = false; return; }
        int[] price = { 20, 5, 10, 500 };
        if (Wallet.Money < price[item]) { Say("You short"); return; }
        Wallet.Money -= price[item];

        if (item == 0) smokes += 5;
        else if (item == 1) drinks++;
        else if (item == 2) me.Health = me.MaxHealth;
        else me.Armor = 100;
        Save();
        Say("Got it");
    }

    private void Act(Ped me, string what)
    {
        menu = false;
        if (what == "Close") return;
        if (what == "Stop") { me.Task.ClearAll(); acting = false; return; }

        string scenario;
        if (what == "Sit") scenario = "WORLD_HUMAN_PICNIC";
        else if (what == "Lean") scenario = "WORLD_HUMAN_LEANING";
        else if (what == "Phone") scenario = "WORLD_HUMAN_STAND_MOBILE";
        else if (what == "Smoke")
        {
            if (smokes == 0) { Say("No smokes. Hit the store"); return; }
            smokes--;
            Save();
            scenario = "WORLD_HUMAN_SMOKING";
        }
        else
        {
            if (drinks == 0) { Say("No drinks. Hit the store"); return; }
            drinks--;
            Save();
            scenario = "WORLD_HUMAN_DRINKING";
        }

        me.Task.ClearAll();
        Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE, me.Handle, scenario, 0, true);
        acting = true;
    }

    private string FilePath() { return Path.Combine(BaseDirectory, "chill.txt"); }

    private void Save()
    {
        try { File.WriteAllText(FilePath(), smokes + "," + drinks); } catch { }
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
