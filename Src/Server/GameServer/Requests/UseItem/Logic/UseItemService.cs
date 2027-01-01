using Puniemu.Src.Server.GameServer.DataClasses;
using Puniemu.Src.Server.GameServer.Logic;
using Puniemu.Src.Server.GameServer.Logic.Mst;
using Puniemu.Src.Server.GameServer.Requests.UseItem.DataClasses;
using Puniemu.Src.TableParser.DataClasses;
using Puniemu.Src.TableParser.Logic;

namespace Puniemu.Src.Server.GameServer.Requests.UseItem.Logic
{
    // Thrown for "cannot use on this target" cases the client normally
    // prevents (max level, no such skill, not owned). The handler turns it
    // into a MsgBox; the item is never spent in that case because every
    // method validates before SpendItem().
    public class ItemUseException : Exception
    {
        public ItemUseException(string message) : base(message) { }
    }

    public class UseItemService
    {
        public TableParser<YwpUserItem> UserItem;
        public TableParser<YwpUserYoukai> UserYoukai;
        public TableParser<YwpUserYoukaiSkill> UserYoukaiSkill;
        public TableParser<YwpUserYoukaiBonusEffect> UserBonusEffect;

        private readonly YwpMstItem _itemInfo;
        private readonly int _itemId;
        private readonly long _youkaiId;
        private readonly int _cnt;

        // Soult (ひっさつ) level floors, max level 7 (ywp_mst_youkai_skill_level).
        private static readonly int[] SoultFloors = { 0, 0, 1000, 3000, 7000, 13000, 22000, 34000 };
        // G技 level floors, max level 5 (ywp_mst_youkai_strong_skill_level
        // only has levels 1-5; the秘伝書 params 1000/2000/3000 match these).
        private static readonly int[] StrongFloors = { 0, 0, 1000, 3000, 7000, 13000 };

        public UseItemService(int itemId, long youkaiId, int cnt, TableParser<YwpUserItem> userItem,
            TableParser<YwpUserYoukai> userYoukai, TableParser<YwpUserYoukaiSkill> userYoukaiSkill,
            YwpMstItem itemInfo, TableParser<YwpUserYoukaiBonusEffect> userBonusEffect)
        {
            _youkaiId = youkaiId;
            _itemId = itemId;
            _cnt = Math.Max(1, cnt);
            UserItem = userItem;
            UserYoukai = userYoukai;
            UserYoukaiSkill = userYoukaiSkill;
            _itemInfo = itemInfo;
            UserBonusEffect = userBonusEffect;
        }

        // Ownership check across all rows for this item (duplicates exist in
        // some accounts); spend from rows with a positive count.
        public void SpendItem()
        {
            var rows = UserItem.Items.Where(x => x.ItemId == _itemId && x.Count > 0).ToList();
            if (rows.Sum(x => (long)x.Count) < _cnt)
                throw new KeyNotFoundException("Not enough of item");
            int left = _cnt;
            foreach (var row in rows)
            {
                int take = Math.Min(left, row.Count);
                row.Count -= take;
                left -= take;
                if (left == 0) break;
            }
        }

        public void SpendOnly() => SpendItem();

        private YwpUserYoukai RequireOwnedYoukai()
        {
            var y = UserYoukai.Items.FirstOrDefault(x => x.YoukaiId == _youkaiId);
            if (y == null)
                throw new ItemUseException("Yo-kai not owned.");
            return y;
        }

        private YwpMstYoukai RequireMstYoukai()
        {
            var mst = new TableParser<YwpMstYoukai>(
                DataManager.Logic.DataManager.GameDataManager.GetTableStringFromJson("ywp_mst_youkai"));
            var entry = mst.Items.FirstOrDefault(x => x.YoukaiId == _youkaiId);
            if (entry == null)
                throw new ItemUseException("Yo-kai not found in master.");
            return entry;
        }

        // type 1: exp orb. youkaiExp in the response, youkaiSkillExp null.
        public async Task<UserYoukaiResultListRes> UseExporb(string gdkey)
        {
            var yokai = RequireOwnedYoukai();
            var mstEntry = RequireMstYoukai();
            if (yokai.Level >= mstEntry.MaxLevel)
                throw new ItemUseException("Yo-kai is at max level.");
            if (yokai.IsLockedLevel == 1)
                throw new ItemUseException("Yo-kai level is locked.");
            SpendItem();
            var result = new UserYoukaiResultListRes(yokai, mstEntry);
            await MoneyExpManager.GiveYoukaiExp(result, yokai, _youkaiId,
                _itemInfo.ItemParam * _cnt, mstEntry, gdkey);
            result.IsMaxLevel = yokai.Level >= mstEntry.MaxLevel;
            result.CanEvolve = mstEntry.EvolutionLevel > 0 && yokai.Level >= mstEntry.EvolutionLevel;
            return result;
        }

        // type 28: limit-break + level MAX ticket.
        public UserYoukaiResultListRes UseSodateTicket()
        {
            var yokai = RequireOwnedYoukai();
            var mstEntry = RequireMstYoukai();
            SpendItem();
            var result = new UserYoukaiResultListRes(yokai, mstEntry);
            result.Before.Level = yokai.Level;
            result.Before.Exp = (int)Math.Min(yokai.Exp, int.MaxValue);
            result.Before.ExpBar.Denominator = yokai.ExpDenominator;
            result.Before.ExpBar.Numerator = yokai.ExpNumerator;
            result.Before.ExpBar.Percentage = yokai.Percentage;
            yokai.BreakLimitCount += _cnt;
            yokai.Level = mstEntry.MaxLevel;
            yokai.IsLockedLevel = 0;
            yokai.Hp = mstEntry.MaxHp;
            yokai.Atk = mstEntry.MaxAtk;
            yokai.ExpDenominator = 0;
            yokai.ExpNumerator = 0;
            yokai.Percentage = 0;
            result.After.Level = yokai.Level;
            result.After.Exp = result.Before.Exp;
            result.After.ExpBar.Denominator = 0;
            result.After.ExpBar.Numerator = 0;
            result.After.ExpBar.Percentage = 0;
            result.IsMaxLevel = true;
            result.IsLockLevel = false;
            result.CanEvolve = mstEntry.EvolutionLevel > 0 && yokai.Level >= mstEntry.EvolutionLevel;
            return result;
        }

        // type 3: soult booster. param = points, except param 0 / param2 1
        // items (神ひっさつの秘伝書 etc) which raise the level by 1 outright.
        // youkaiSkillExp in the response, youkaiExp null.
        public UseItemSkillResult UseSoultBooster()
        {
            RequireOwnedYoukai();
            var skillItem = UserYoukaiSkill.Items.FirstOrDefault(x => x.YoukaiId == _youkaiId);
            if (skillItem == null)
            {
                // Owned but the skill row was never granted: create it at
                // level 1 instead of failing the use.
                skillItem = new YwpUserYoukaiSkill
                {
                    YoukaiId = _youkaiId, Level = 1, Points = 0,
                    PercentageDenominator = 1000, PercentageNumerator = 0, Percentage = 0
                };
                UserYoukaiSkill.AddItem(skillItem);
            }
            if (skillItem.Level >= 7)
                throw new ItemUseException("S-Move is at max level.");
            SpendItem();

            int points;
            if (_itemInfo.ItemParam > 0)
                points = skillItem.Points + _itemInfo.ItemParam * _cnt;
            else
                points = SoultFloors[Math.Min(7, skillItem.Level + _cnt)];
            points = Math.Min(points, SoultFloors[7]);

            var res = new UseItemSkillResult { YoukaiID = _youkaiId };
            res.Before.Level = skillItem.Level;
            res.Before.Exp = skillItem.Points;
            res.Before.ExpBar.Denominator = skillItem.PercentageDenominator;
            res.Before.ExpBar.Numerator = skillItem.PercentageNumerator;
            res.Before.ExpBar.Percentage = skillItem.Percentage;

            int level = 1;
            for (int i = 2; i <= 7; i++)
                if (points >= SoultFloors[i]) level = i;
            int denom = level >= 7 ? 0 : SoultFloors[level + 1] - SoultFloors[level];
            int numer = level >= 7 ? 0 : points - SoultFloors[level];
            skillItem.Level = level;
            skillItem.Points = points;
            skillItem.PercentageDenominator = denom;
            skillItem.PercentageNumerator = numer;
            skillItem.Percentage = denom > 0 ? numer * 100 / denom : 0;

            res.IsMaxLevel = level >= 7;
            res.After.Level = level;
            res.After.Exp = points;
            res.After.ExpBar.Denominator = denom;
            res.After.ExpBar.Numerator = numer;
            res.After.ExpBar.Percentage = skillItem.Percentage;
            return res;
        }

        // type 10: スキルの秘伝書 - bonus-effect level +1 (max 5, per
        // ywp_mst_youkai_bonus_effect_level). Neither exp field is set.
        public void UseBonusEffectBooster()
        {
            RequireOwnedYoukai();
            var bonusItem = UserBonusEffect.Items.FirstOrDefault(x => x.YoukaiID == _youkaiId);
            if (bonusItem == null)
            {
                if (!MstBonusEffectManager.IsHaveBonusEffect(_youkaiId))
                    throw new ItemUseException("Yo-kai does not have a skill.");
                bonusItem = new YwpUserYoukaiBonusEffect
                {
                    YoukaiID = _youkaiId, BonusEffectLevel = 1,
                    BonusEff2ActivatedFlg = 0, BonusEff3ActivatedFlg = 0
                };
                UserBonusEffect.AddItem(bonusItem);
            }
            if (bonusItem.BonusEffectLevel >= 5)
                throw new ItemUseException("Skill is at max level.");
            SpendItem();
            bonusItem.BonusEffectLevel = Math.Min(5,
                bonusItem.BonusEffectLevel + Math.Max(1, _itemInfo.ItemParam) * _cnt);
        }

        // type 13: G技 points. type 23: Gの書 teaches the G skill, so a
        // missing row is created at level 1 (it is not a level book; the
        // 17 target youkai are exactly the strong-skill master rows whose
        // last column is this itemId). Rows: youkaiId|level|points|denom|numer|pct.
        public string UseStrongSkill(string? strongStr, bool teach)
        {
            RequireOwnedYoukai();
            var rows = string.IsNullOrEmpty(strongStr)
                ? new List<string[]>()
                : strongStr.Split('*', StringSplitOptions.RemoveEmptyEntries)
                    .Select(r => r.Split('|')).ToList();
            var row = rows.FirstOrDefault(f => f.Length >= 2
                && long.TryParse(f[0], out var id) && id == _youkaiId);

            if (teach)
            {
                SpendItem();
                if (row == null)
                    rows.Add(new[] { _youkaiId.ToString(), "1", "0", "1000", "0", "0" });
                return string.Join("*", rows.Select(f => string.Join("|", f)));
            }

            if (row == null)
                throw new ItemUseException("Yo-kai does not have a G技.");
            int level = int.TryParse(row[1], out var lv) ? lv : 1;
            if (level >= 5)
                throw new ItemUseException("G技 is at max level.");
            SpendItem();
            int points = row.Length >= 3 && int.TryParse(row[2], out var pt) ? pt : 0;
            points = Math.Min(StrongFloors[5], points + _itemInfo.ItemParam * _cnt);
            level = 1;
            for (int i = 2; i <= 5; i++)
                if (points >= StrongFloors[i]) level = i;
            int denom = level >= 5 ? 0 : StrongFloors[level + 1] - StrongFloors[level];
            int numer = level >= 5 ? 0 : points - StrongFloors[level];
            rows[rows.IndexOf(row)] = new[]
            {
                _youkaiId.ToString(), level.ToString(), points.ToString(),
                denom.ToString(), numer.ToString(),
                denom > 0 ? (numer * 100 / denom).ToString() : "0"
            };
            return string.Join("*", rows.Select(f => string.Join("|", f)));
        }

        // types 21/26: skill-2 unlock / re-roll books. There is no separate
        // user table for skill 2 in the login table list, so the spend plus
        // the returned tables is the whole wire effect we can reproduce;
        // validate the target so a stale selection fails cleanly.
        public void UseSkill2Book()
        {
            if (_youkaiId != 0)
                RequireOwnedYoukai();
            SpendItem();
        }
    }
}
