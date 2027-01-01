namespace Puniemu.Src.Server.GameServer.DataClasses
{
    // ywp_mst_item columns (11): id|type|name|param|param2|desc|icon|effect|?|?|menuUseFlg
    // col10 (MenuUseFlg) is 1 exactly for the types usable from the item menu
    // via useItem.nhn (1,3,9,10,13,14,18,19,21,22,23,26,28,29 in the
    // 2026-12 master); every other type is spent by its own screen
    // (food/ofuda in battle, coins in gacha, fuse items in conflate, ...).
    public class YwpMstItem
    {
        public int ItemID { get; set; }
        public ItemType ItemType { get; set; }
        public string ItemName { get; set; }
        public int ItemParam { get; set; }
        // Second parameter. Meaning depends on type: food rank (2),
        // "level +1 guaranteed" flag (3, when param is 0), ofuda kind (8),
        // target youkaiId (9), duration seconds (14/18/19),
        // watchId (22; param is the mapId), rank (28).
        public int ItemParam2 { get; set; }
        public string ItemDescription { get; set; }
        public string ItemIconPath { get; set; }
        public string ItemEffectPath { get; set; }
        public int Unk1 { get; set; }
        public int Unk2 { get; set; }
        public int MenuUseFlg { get; set; }
    }

    public enum ItemType
    {
        Exporb = 1,               // param = exp to add
        Food = 2,                 // param = food type, param2 = rank 1-4 (gameUseItem)
        SoultBooster = 3,         // param = soult points; param 0 + param2 1 = level +1
        CrankCoin = 4,            // gacha coin
        FuseItem = 5,             // conflate material
        Watchpart = 7,            // watch manufact material
        Ofuda = 8,                // battle item, param2 = kind 1-4 (gameStart/gameUseItem)
        MapWarpItem = 9,          // param = mapId to open, param2 = target youkaiId
        BonusEffectBooster = 10,  // スキルの秘伝書: bonus-effect (skill) level +1, max 5
        YokodoriTicket = 11,
        GenkiDrink = 12,          // param = genki recovered
        StrongSkillBooster = 13,  // ひっさつGの秘伝書: param = G points, max level 5
        YPointUpTimed = 14,       // param2 = duration sec
        GateHeal = 15,
        GateBall = 16,
        GtOil = 17,
        HpUpTimed = 18,           // param = HP up, param2 = duration sec
        AtkUpTimed = 19,          // param = ATK up, param2 = duration sec
        StaminaDrink = 20,
        Skill2Book = 21,          // 英雄の書 etc: adds skill 2 (NOT a soult level book)
        WatchBook = 22,           // param = mapId, param2 = watchId
        StrongSkillBook = 23,     // Gの書: teaches the G skill (NOT a level book)
        FuelTank = 24,
        VoteItem = 25,
        Skill2RerollBook = 26,    // ミカクニン族の書物: re-roll skill 2
        OshiPoint = 27,
        SodateTicket = 28,        // limit-break + level MAX, param2 = rank 11-14
        RankUpItem = 29,          // アゲランクの秘宝
        YPoint = 81,
        NyanGem = 82,
        ShuffleStone = 83,
        Ticket = 99,
    }
}
