using System;
using System.IO;
using GTA;
using GTA.Native;

// Money that also works as a custom character: it uses your last story character's cash
internal static class Wallet
{
    private static readonly int[] Story =
    {
        Game.GenerateHash("player_zero"), Game.GenerateHash("player_one"), Game.GenerateHash("player_two")
    };
    private static int last = -1;

    public static int Money
    {
        get
        {
            var value = new OutputArgument();
            Function.Call(Hash.STAT_GET_INT, Stat(), value, -1);
            return value.GetResult<int>();
        }
        set { Function.Call(Hash.STAT_SET_INT, Stat(), Math.Max(0, value), true); }
    }

    private static int Stat()
    {
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wallet.txt");
        int who = Array.IndexOf(Story, Game.Player.Character.Model.Hash);

        if (who >= 0)
        {
            if (who != last)
            {
                last = who;
                try { File.WriteAllText(path, who.ToString()); } catch { }
            }
        }
        else
        {
            // Custom body: use whoever you were before (Franklin if unknown)
            try { who = int.Parse(File.ReadAllText(path)); } catch { who = 1; }
        }
        return Game.GenerateHash("SP" + who + "_TOTAL_CASH");
    }
}
