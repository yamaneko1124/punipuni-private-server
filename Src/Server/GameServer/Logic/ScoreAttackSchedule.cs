using System.Linq;

namespace Puniemu.Src.Server.GameServer.Logic
{
    // Score attack runs Mon 02:00 - Sun 23:59 JST officially, with
    // Mon 00:00-02:00 as tally time. On this private server it is always
    // open, so the period starts Mon 00:00: a 02:00 start would read as
    // not-yet-started/tallying (集計中) every Monday 00:00-02:00 even
    // with status=1. status/remainSec must likewise never read as
    // tallying, which is what missing keys (client default 0) produced.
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

        public static DateTime StartJst() => WeekMondayJst();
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

        // Point every score-attack master row in a response at the
        // current week. All handlers returning the table must do this:
        // the stored row spans 2000-2099, so mixing raw and rewritten
        // rows across init/result/game-start leaves the client period
        // inconsistent depending on which response it last stored.
        public static void ApplyPeriod(Newtonsoft.Json.Linq.JArray? rows)
        {
            if (rows == null) return;
            foreach (var row in rows.OfType<Newtonsoft.Json.Linq.JObject>())
            {
                row["startDt"] = StartJst().ToString("yyyy-MM-dd HH:mm:ss");
                row["endDt"] = EndJst().ToString("yyyy-MM-dd HH:mm:ss");
                row["startSec"] = StartSecUtc();
                row["endSec"] = EndSecUtc();
            }
        }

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
