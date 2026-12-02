using System;
using System.Collections.Generic;
using InkboundAccess.Combat;

internal static class Program
{
    private static int _checks;
    private static readonly ZoneTransitions Transitions = new ZoneTransitions();

    private static ZoneTransitions.Zone Zone(string id, string damage, bool danger = true) => new ZoneTransitions.Zone
    {
        Id = id, Damage = damage, Speech = id + " " + damage, Danger = danger,
    };

    private static void Check(string expected, params ZoneTransitions.Zone[] zones) => CheckContext(expected, "combat1", true, false, zones);

    private static void CheckContext(string expected, string context, bool inside, bool repeat, params ZoneTransitions.Zone[] zones)
    {
        string actual = string.Join(";", Transitions.Read(context, inside, zones, repeat, "Combat area"));
        if (actual != expected) throw new Exception($"Expected [{expected}], got [{actual}]");
        _checks++;
    }

    private static void Main()
    {
        CheckObjectIdentities();
        CheckReusableIdentities();
        Check("Combat area");
        Check(""); // Remaining on clear ground is silent.
        Check("cone 10", Zone("cone", "10"));
        Check("", Zone("cone", "10"));
        Check("circle 5", Zone("cone", "10"), Zone("circle", "5"));
        Check("", Zone("circle", "5")); // Leaving just one overlapping threat is silent.
        Check("circle 15", Zone("circle", "15")); // Scaling band changes without leaving.
        Check("", Zone("circle", "15"));
        Check("blight 8", Zone("circle", "15"), Zone("blight", "8"));
        Check("", Zone("blight", "8")); // No clear-ground announcement while blight remains.
        Check("Combat area");
        Check("cone 10;blight 8", Zone("cone", "10"), Zone("blight", "8"));
        CheckContext("cone 10;blight 8", "combat1", true, true, Zone("cone", "10"), Zone("blight", "8"));
        Check("", Zone("cone", "10"), Zone("blight", "8")); // Repeating does not cause another entry.
        Check("Combat area;aura helpful", Zone("aura", "helpful", false));
        Check("", Zone("aura", "helpful", false));
        CheckContext("Combat area;aura helpful", "combat1", true, true, Zone("aura", "helpful", false));
        CheckContext("", "combat1", false, false); // Cursor outside arena must not claim clear combat ground.
        CheckContext("", "combat1", false, true);
        Check("Combat area");
        CheckContext("cone 10", "combat2", true, false, Zone("cone", "10"));
        CheckContext("cone 10", "combat3", true, false, Zone("cone", "10")); // Context changes discard old memberships.
        Transitions.Reset();
        CheckContext("cone 10", "combat3", true, false, Zone("cone", "10"));
        Transitions.Reset();
        var cone = Zone("cone", "10"); cone.ExitSpeech = "cone out";
        var circle = Zone("circle", "5"); circle.ExitSpeech = "circle out";
        Check("cone 10;circle 5", cone, circle);
        Check("cone out", circle);
        Check("Combat area");
        Check("cone 10", cone);
        CheckContext("cone out", "combat1", false, false);
        CheckContext("", "combat1", false, false);
        CheckTeamWarnings();
        CheckSpawnZones();
        CheckCharacterEntries();
        Console.WriteLine($"PASS: {_checks} checks covering object identities, overlaps, scaling, blight, clear ground, auras, repeat, arena bounds, team warnings, character entries and reset.");
    }

    private static void CheckCharacterEntries()
    {
        var entries = new ZoneEntries();
        var cursor = new ZoneEntries();
        var current = new List<ZoneTransitions.Zone> { Zone("room:1", "room", false) };
        void Read(string expected, string off = "", string context = "stage:player")
        {
            string actual = string.Join(";", entries.Read(context, current).ConvertAll(zone => zone.Id));
            if (expected != actual) throw new Exception($"Character entries: expected [{expected}], got [{actual}]");
            _checks++;
            actual = string.Join(";", entries.Exited.ConvertAll(zone => zone.Id));
            if (off != actual) throw new Exception($"Character exits: expected [{off}], got [{actual}]");
            _checks++;
        }
        Read(""); // Loading establishes membership without pretending the character walked in.
        Read("");
        foreach (var id in new[] { "passage:2", "arena:3", "intent:4", "ground:5", "hostile-aura:6", "friendly-aura:7", "spawn:8" })
        {
            current.Add(Zone(id, id, !id.Contains("friendly")));
            Read(id); // Every zone type reports entry, even while other zones overlap.
            Read("");
        }
        current[0].Speech = "renamed room";
        current[2].Damage = "new damage estimate";
        Read(""); // Content updates are not entries.
        cursor.Read("stage:player", new List<ZoneTransitions.Zone>());
        cursor.Read("stage:player", current);
        Read(""); // Inspecting elsewhere cannot consume or reset character membership.
        current.RemoveAll(zone => zone.Id == "ground:5");
        Read("", "ground:5"); // Only the departed zone is off; overlapping memberships stay quiet.
        current.Add(Zone("ground:5", "ground"));
        Read("ground:5");
        current.Add(Zone("ground:5", "duplicate"));
        Read(""); // Duplicate source records do not repeat an entry.
        Read("", context: "new-stage:player");
        entries.Reset();
        Read("");
        current.Clear();
        Read("", "arena:3;friendly-aura:7;ground:5;hostile-aura:6;intent:4;passage:2;room:1;spawn:8");
        current.Add(Zone("room:9", "room", false));
        current.Add(Zone("friendly-aura:10", "helpful", false));
        Read("friendly-aura:10;room:9");
        current.Clear();
        current.Add(Zone("line:11", "8"));
        current.Add(Zone("pool:12", "2"));
        Read("line:11;pool:12", "friendly-aura:10;room:9"); // One batch contains both sets of changes.
        current.Reverse();
        Read(""); // Collection order never manufactures a top zone or transition.
        current[0].Name = "Pool source";
        Read("");
        current[0].Name = "Latest pool source";
        current.Clear();
        Read("", "line:11;pool:12");
        if (entries.Exited.Find(zone => zone.Id == "pool:12").Name != "Pool source")
            throw new Exception("Exits must retain copied source labels after native objects or records disappear");
        _checks++;
        current.Add(Zone("circle:5:band:1", "18"));
        current.Add(Zone("circle:5:band:2", ""));
        current.Add(Zone("circle:6", "9"));
        Read("circle:5:band:1;circle:5:band:2;circle:6");
        current[0].Damage = "10";
        Read("");
        current.RemoveAt(0);
        Read("", "circle:5:band:1");
        current.Add(Zone("circle:5:band:1", "10"));
        Read("circle:5:band:1");
        Read("");

        var location = new ZoneLocation();
        void Location(string expected, string id, string name, string context = "stage:player")
        {
            string actual = location.Read(context, id, name);
            if (actual != expected) throw new Exception($"Environment: expected [{expected}], got [{actual}]");
            _checks++;
        }
        Location(null, "room:1", "Room 1");
        Location(null, "room:1", "Room 1");
        Location("Passage", "passage:2", "Passage");
        current.Add(Zone("aura:13", "helpful", false));
        Read("aura:13");
        Location(null, "passage:2", "Passage"); // Temporary coverage cannot replace the environment.
        Location("Room 2", "room:3", "Room 2");
        Location(null, "room:3", "Room 2", "new-stage:player");
        location.Reset();
        Location(null, "room:1", "Room 1");
    }

    private static void CheckTeamWarnings()
    {
        var changes = new ZoneTransitions();
        var warning = new ZoneTransitions.Zone { Id = "boss:attack", Speech = "Team effect\nYou\nNext turn" };
        var active = new List<ZoneTransitions.Zone> { warning };
        void Count(int expected, string context, List<ZoneTransitions.Zone> current)
        {
            int actual = changes.Read(context, false, current, false, null).Count;
            if (actual != expected) throw new Exception($"Team warning: expected {expected}, got {actual}");
            _checks++;
        }
        Count(1, "turn1", active);
        Count(0, "turn1", active);
        warning.Speech = "Team effect\nYou and ally\nNext turn";
        Count(1, "turn1", active);
        Count(0, "turn1", new List<ZoneTransitions.Zone>()); // Cancellation is silent.
        Count(1, "turn1", active); // A returning native intent is a new warning.
        Count(1, "turn2", active);
        Count(0, "turn2", active);
    }

    private static void CheckSpawnZones()
    {
        var transitions = new ZoneTransitions();
        var first = new ZoneTransitions.Zone { Id = "spawn:1", Speech = "Incoming spawn 1\nSpawn zone" };
        var second = new ZoneTransitions.Zone { Id = "spawn:2", Speech = "Incoming spawn 2\nSpawn zone" };
        var both = new List<ZoneTransitions.Zone> { first, second };
        var entered = transitions.Read("combat", true, both, false, "Combat area");
        if (entered.Count != 3 || !entered.Contains(first.Speech) || !entered.Contains(second.Speech))
            throw new Exception("Overlapping spawn markers must both be inspectable without claiming danger");
        _checks++;
        if (transitions.Read("combat", true, both, false, "Combat area").Count != 0)
            throw new Exception("Unchanged spawn membership must remain quiet");
        _checks++;
        if (transitions.Read("combat", true, both, true, "Combat area").Count != 3)
            throw new Exception("Explicit cursor inspection must repeat both spawn markers");
        _checks++;
        if (transitions.Read("combat", true, new List<ZoneTransitions.Zone>(), false, "Combat area").Count != 0)
            throw new Exception("Materializing spawns must not produce a hazard leave or target-out announcement");
        _checks++;
    }

    private static void CheckObjectIdentities()
    {
        var numbers = new IdentityNumbers();
        void Identity(int expected, int entity, string name, string scenario)
        {
            int actual = numbers.Get(entity, name);
            if (expected != actual) throw new Exception($"{scenario}: expected {expected}, got {actual}");
            _checks++;
        }
        Identity(1, 50, "Jabber", "first observed Jabber (read without a number)");
        Identity(2, 10, "Jabber", "second Jabber has a distinct identity regardless of entity ordering");
        Identity(1, 20, "Crab", "a unique name stays number 1 and reads plain");
        Identity(2, 10, "Jabber", "scanner/cursor/events resolve the same entity");
        Identity(3, 60, "Jabber", "reinforcements do not reuse dead enemies' numbers");
        Identity(1, 50, "Jabber", "returning or dead entity keeps its original number");
        Identity(2, 10, "Jabber", "aim changes do not renumber survivors");
        numbers.Clear();
        Identity(1, 10, "Jabber", "next combat clears both entity identities and counters");
        Identity(2, 50, "Jabber", "previous first enemy has no stale identity");
        Identity(1, 20, "Crab", "all kind counters reset");
        numbers.Clear();
        numbers.Clear();
        Identity(1, 100, "Jabber", "repeated lifecycle resets are safe");
    }

    private static void CheckReusableIdentities()
    {
        var numbers = new ReusableIdentityNumbers();
        var present = new HashSet<int> { 1, 2, 3, 4 };
        void Identity(int expected, int entity, string name, string scenario)
        {
            int actual = numbers.Get(entity, name, id => present.Contains(id));
            if (expected != actual) throw new Exception($"{scenario}: expected {expected}, got {actual}");
            _checks++;
        }
        Identity(1, 1, "Chest", "first chest reads plain");
        Identity(2, 2, "Chest", "second chest is numbered 2");
        Identity(1, 3, "Gold", "a unique name reads plain");
        Identity(3, 4, "Chest", "third chest is numbered 3");
        present.Remove(2);
        Identity(1, 1, "Chest", "present objects keep their numbers");
        Identity(3, 4, "Chest", "removal does not renumber survivors");
        present.Add(5);
        Identity(2, 5, "Chest", "a new object takes the lowest freed number");
        present.Remove(1); present.Remove(4); present.Remove(5); present.Add(6);
        Identity(1, 6, "Chest", "a name left alone reads plain again");
        present.Add(7);
        Identity(2, 7, "Gold", "gold counts only its own present holders");
        Identity(1, 3, "Coin", "a renamed entity is assigned under its new name");
    }
}
