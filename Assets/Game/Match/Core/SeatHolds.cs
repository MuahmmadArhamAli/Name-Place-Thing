using System;
using System.Collections.Generic;
using NamePlaceThing.Session;

namespace NamePlaceThing.Match
{
    // Which departed players the host holds a seat for, and for how long (request 14). A drop holds the seat for
    // RoomCapacity.SEAT_HOLD_SECONDS; a voluntary leave and a kick hold nothing. A return slot's deadline is the end
    // of its hold; the slot itself may outlive it to give a same-round seat back (request 13).
    internal static class SeatHolds
    {
        public const double HOLD_SECONDS = RoomCapacity.SEAT_HOLD_SECONDS;

        public static double HoldUntil(bool dropped, double now) => dropped ? now + HOLD_SECONDS : now;

        public static bool IsHeld(RoundReturnSlot slot, double now) => now < slot.Deadline;

        // After a migration the new host holds a seat for every missing player, except a host that handed the room
        // over on purpose (follow-up "voluntary-transfer away row").
        public static bool HoldsAfterResume(string identity, string previousHost, bool previousHostLeftVoluntarily) =>
            !(previousHostLeftVoluntarily && identity == previousHost);

        // Seats held for players who are not in the room now, sorted so a change is easy to detect.
        public static string[] HeldIdentities(IReadOnlyDictionary<string, RoundReturnSlot> slots, Func<string, bool> isAdmitted,
            double now)
        {
            var held = new List<string>();
            foreach (var pair in slots)
            {
                if (!IsHeld(pair.Value, now) || isAdmitted(pair.Key)) continue;
                held.Add(pair.Key);
            }
            held.Sort(StringComparer.Ordinal);
            return held.ToArray();
        }
    }
}
