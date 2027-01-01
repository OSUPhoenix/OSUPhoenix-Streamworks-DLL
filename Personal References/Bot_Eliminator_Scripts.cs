// ============================================================================
// Bot Eliminator — Streamer.bot Scripts
// All three scripts are thin wrappers around BotEliminatorManager in OSWTools.dll
// ============================================================================


// ── Script 1: Add That Guy ────────────────────────────────────────────────────
// Attach to your !addbot command (mods/broadcaster only)
// Usage: !addbot <username> <platform>
// Example: !addbot nightbot twitch

using OSWTools.BotEliminator;

public class CPHInline
{
    public bool Execute()
    {
        if (!CPH.TryGetArg("user", out string user) || string.IsNullOrEmpty(user))
            return false;

        bool isBroadcaster = CPH.TryGetArg("isBroadcaster", out bool b) && b;
        bool isMod         = CPH.TryGetArg("isModerator",   out bool m) && m;
        if (!isBroadcaster && !isMod)
        {
            CPH.LogWarn($"[Bot Eliminator] {user} is not authorized.");
            return false;
        }

        if (!CPH.TryGetArg("rawInput", out string rawInput) || string.IsNullOrWhiteSpace(rawInput))
        {
            CPH.SendMessage("Usage: !addbot <username> <platform> — e.g. !addbot nightbot twitch");
            return false;
        }

        string[] parts = rawInput.Trim().Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            CPH.SendMessage("Usage: !addbot <username> <platform> — e.g. !addbot nightbot twitch");
            return false;
        }

        var manager = new BotEliminatorManager(CPH);
        var result  = manager.AddUser(parts[1], parts[0]);
        CPH.SendMessage(result.Message);
        return true;
    }
}


// ── Script 2: Settings UI ────────────────────────────────────────────────────
// Attach to a button or command to open the exclusion list manager

using OSWTools.BotEliminator;

public class CPHInline
{
    public bool Execute()
    {
        var manager = new BotEliminatorManager(CPH);
        manager.ShowSettings();
        return true;
    }
}


// ── Script 3: Ignore That Guy Checker ────────────────────────────────────────
// Insert this at the top of any action to block excluded users from triggering it

using OSWTools.BotEliminator;

public class CPHInline
{
    public bool Execute()
    {
        if (!CPH.TryGetArg("user", out string user) || string.IsNullOrWhiteSpace(user))
            return true;

        var manager = new BotEliminatorManager(CPH);
        return !manager.IsExcluded(user);
    }
}
