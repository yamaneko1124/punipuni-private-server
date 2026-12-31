using Newtonsoft.Json.Linq;
using Puniemu.Src.Server.GameServer.DataClasses;
using Puniemu.Src.Server.GameServer.Logic;
using Puniemu.Src.Server.GameServer.Requests.UseItem.DataClasses;
using Puniemu.Src.TableParser.DataClasses;
using Puniemu.Src.TableParser.Logic;

namespace Puniemu.Src.Server.GameServer.Requests.UseItem.Logic
{
    public class UseItemService
    {
        public TableParser<YwpUserItem> UserItem;

        public TableParser<YwpUserYoukai> UserYoukai;

        public TableParser<YwpUserYoukaiSkill> UserYoukaiSkill;

        public TableParser<YwpUserYoukaiBonusEffect> UserBonusEffect;
        private YwpMstItem _itemInfo;

        private int _itemId;

        private long _youkaiId;
        public UseItemService(int itemId, long youkaiId, TableParser<YwpUserItem> userItem, TableParser<YwpUserYoukai> userYoukai, 
            TableParser<YwpUserYoukaiSkill> userYoukaiSkill, TableParser<YwpMstItem> ywpMstItem, TableParser<YwpUserYoukaiBonusEffect> userBonusEffect)
        {
            _youkaiId = youkaiId;
            _itemId = itemId;
            UserItem = userItem;
            UserYoukai = userYoukai;
            UserYoukaiSkill = userYoukaiSkill;
            _itemInfo = ywpMstItem.Items.Where(x => x.ItemID == itemId).First();
            UserBonusEffect = userBonusEffect;
        }

        private void SpendItem()
        {
            var itemInfo = UserItem.Items.Where(x => x.ItemId == _itemId).FirstOrDefault();
            if(itemInfo == null || itemInfo.Count <= 0)
            {
                throw new KeyNotFoundException("Not enough of item");
            }
            itemInfo!.Count--;
        }

        public async Task<UserYoukaiResultListRes> UseExporb(string gdkey)
        {
            SpendItem();
            var expToAdd = _itemInfo.ItemParam;

            var mstYokai = new TableParser<YwpMstYoukai>(DataManager.Logic.DataManager.GameDataManager.GetTableStringFromJson("ywp_mst_youkai"));

            var yokaiToGive = UserYoukai.Items.Where(x => x.YoukaiId == _youkaiId).First();
            YwpMstYoukai mstYokaiEntry = mstYokai.Items.Where(x => x.YoukaiId == _youkaiId).First();
            var result = new UserYoukaiResultListRes(yokaiToGive, mstYokaiEntry);
            await MoneyExpManager.GiveYoukaiExp(result, yokaiToGive, _youkaiId, expToAdd, mstYokaiEntry, gdkey);

            return result;
        }

        public UseItemSkillResult UseSoultBooster()
        {
            var skillItem = UserYoukaiSkill.Items.First(x => x.YoukaiId == _youkaiId);
            var currentLevel = skillItem.Level;
            if (currentLevel >= 7)
            {
                throw new MaxLevelException();
            }
            SpendItem();
        
            var soulGain = _itemInfo.ItemParam;

            var skillUpdateRes = YoukaiManager.AddExpToSkill(UserYoukaiSkill, _youkaiId, soulGain);

            skillItem.Points = skillUpdateRes.After.Exp;
            skillItem.Level = skillUpdateRes.After.Level;
            skillItem.PercentageDenominator = skillUpdateRes.After.ExpBar.Denominator;
            skillItem.PercentageNumerator = skillUpdateRes.After.ExpBar.Numerator;
            skillItem.Percentage = skillUpdateRes.After.ExpBar.Percentage;

            UseItemSkillResult res = new();
            res.IsMaxLevel = skillUpdateRes.isMaxLevel;
            res.Before = skillUpdateRes.Before;
            res.After = skillUpdateRes.After;
            res.YoukaiID = _youkaiId;
            return res;
        }

        // Strong-skill (G技) rows use the same form as the skill table.
        public string UseStrongSkillBooster(string? strongStr, int levelsToAdd)
        {
            var rows = string.IsNullOrEmpty(strongStr) ? new List<string[]>()
                : strongStr.Split('*', StringSplitOptions.RemoveEmptyEntries).Select(r => r.Split('|')).ToList();
            var row = rows.FirstOrDefault(f => f.Length >= 2 && long.TryParse(f[0], out var id) && id == _youkaiId);
            if (row == null)
                throw new InvalidOperationException("Yo-kai does not have a G技.");
            int level = int.TryParse(row[1], out var lv) ? lv : 1;
            if (level >= 7)
                throw new InvalidOperationException("G技 is at max level.");
            SpendItem();
            int points = row.Length >= 3 && int.TryParse(row[2], out var pt) ? pt : 0;
            if (levelsToAdd > 0)
            {
                // Book: raise level directly, points to that level's floor.
                level = Math.Min(7, level + levelsToAdd);
                points = new[] { 0, 0, 1000, 3000, 7000, 13000, 22000, 34000 }[level];
            }
            else
            {
                points += _itemInfo.ItemParam;
                level = points >= 34000 ? 7 : points >= 22000 ? 6 : points >= 13000 ? 5
                    : points >= 7000 ? 4 : points >= 3000 ? 3 : points >= 1000 ? 2 : 1;
            }
            int denom = level >= 7 ? 0 : new[] { 0, 1000, 2000, 4000, 6000, 9000, 12000 }[level];
            int numer = level >= 7 ? 0 : points - new[] { 0, 0, 1000, 3000, 7000, 13000, 22000 }[level];
            var newRow = new[] { _youkaiId.ToString(), level.ToString(), points.ToString(),
                denom.ToString(), numer.ToString(), denom > 0 ? (numer * 100 / denom).ToString() : "0" };
            rows[rows.IndexOf(row)] = newRow;
            return string.Join("*", rows.Select(f => string.Join("|", f)));
        }

        public UseItemSkillResult UseSkillBook()
        {
            var skillItem = UserYoukaiSkill.Items.First(x => x.YoukaiId == _youkaiId);
            if (skillItem.Level >= 7)
                throw new InvalidOperationException("S-Move is at max level.");
            SpendItem();
            int target = Math.Min(7, skillItem.Level + Math.Max(1, _itemInfo.ItemParam));
            int points = new[] { 0, 0, 1000, 3000, 7000, 13000, 22000, 34000 }[target];
            var res = new UseItemSkillResult { YoukaiID = _youkaiId, IsMaxLevel = target >= 7 };
            res.Before.Level = skillItem.Level; res.Before.Exp = skillItem.Points;
            res.Before.ExpBar.Denominator = skillItem.PercentageDenominator;
            res.Before.ExpBar.Numerator = skillItem.PercentageNumerator;
            res.Before.ExpBar.Percentage = skillItem.Percentage;
            int denom = target >= 7 ? 0 : new[] { 0, 1000, 2000, 4000, 6000, 9000, 12000 }[target];
            skillItem.Level = target; skillItem.Points = points;
            skillItem.PercentageDenominator = denom; skillItem.PercentageNumerator = 0; skillItem.Percentage = 0;
            res.After.Level = target; res.After.Exp = points;
            res.After.ExpBar.Denominator = denom; res.After.ExpBar.Numerator = 0; res.After.ExpBar.Percentage = 0;
            return res;
        }

        public void SpendOnly() => SpendItem();

        public void UseBonusEffectBooster()
        {
            var bonusItem = UserBonusEffect.Items.FirstOrDefault(x => x.YoukaiID  == _youkaiId);
            if(bonusItem == null)
            {
                throw new InvalidOperationException("Yo-kai does not have bonus effect.");
            }
            if(bonusItem.BonusEffectLevel == 5)
            {
                throw new InvalidOperationException("Yo-kai is at max bonus effect level.");
            }
            SpendItem();

            bonusItem.BonusEffectLevel += 1;
        }

    }
}
