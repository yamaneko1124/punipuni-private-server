namespace Puniemu.Src.Server.GameServer.Logic
{
    // Score attack runs Mon 02:00 - Sun 23:59 JST officially, with
    // Mon 00:00-02:00 as tally time. On this private server it is always
    // open: status/remainSec must never read as "tallying" (集計中),
    // which is what missing keys (client default 0) produced.
    public static class ScoreAttackSchedule
    {
        public const int ScoreAttackId = 1068;
        public const int StatusOpen = 1;

        private static DateTime NowJst() => DateTime.UtcNow.AddHours(9);

        public static DateTime WeekMondayJst()
        {
            var now = NowJst();
            int sinceMonday = ((int)now.DayOfWeek + 6) % 7;
            var monday = now.Date.AddDays(-sinceMonday);
            // Past Sunday 23:59:59 (i.e. Monday tally hours): roll to the
            // coming week so remainSec stays positive.
            if (now > monday.AddDays(7).AddSeconds(-1)) monday = monday.AddDays(7);
            return monday;
        }

        public static DateTime StartJst() => WeekMondayJst().AddHours(2);
        public static DateTime EndJst() => WeekMondayJst().AddDays(7).AddSeconds(-1);

        public static long RemainSec()
        {
            var remain = (long)(EndJst() - NowJst()).TotalSeconds;
            return Math.Max(1, remain);
        }

        // Stable within the Mon-Sun week (does not flip at New Year).
        public static int WeekSeq()
        {
            var monday = WeekMondayJst();
            return monday.Year * 100 + (monday.DayOfYear - 1) / 7 + 1;
        }

        public static long StartSecUtc() =>
            new DateTimeOffset(StartJst().AddHours(-9), TimeSpan.Zero).ToUnixTimeSeconds();
        public static long EndSecUtc() =>
            new DateTimeOffset(EndJst().AddHours(-9), TimeSpan.Zero).ToUnixTimeSeconds();

        public static void AddScalars(Dictionary<string, object?> dict, int leagueId = 5)
        {
            dict["scoreAttackStatus"] = StatusOpen;
            dict["scoreAttackRemainSec"] = RemainSec();
            dict["scoreAttackId"] = ScoreAttackId;
            dict["weekSeq"] = WeekSeq();
            dict["leagueId"] = leagueId;
        }
    }
}
