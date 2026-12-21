namespace LocalIME.Core;

public sealed class DictEntry
{
    public DictEntry(string word, string pinyin, string initials, long baseWeight, bool isUserAdded = false)
    {
        Word = word;
        Pinyin = pinyin;
        Initials = initials;
        BaseWeight = baseWeight;
        IsUserAdded = isUserAdded;
    }

    public string Word { get; }
    public string Pinyin { get; }
    public string Initials { get; }
    public long BaseWeight { get; private set; }
    public bool IsUserAdded { get; }

    public void BoostBaseWeight(long weight)
    {
        if (weight > BaseWeight) BaseWeight = weight;
    }

    public int UserCount { get; set; }

    public long EffectiveWeight
    {
        get
        {
            if (UserCount <= 0) return BaseWeight;
            long boostUnit = Math.Max(PinyinDictionary.UserBoostUnit, BaseWeight);
            long w = BaseWeight + (long)UserCount * boostUnit;
            return w < 1 ? 1 : w;
        }
    }
}

public enum CandidateSource
{
    Exact,      // 全拼精确匹配
    Prefix,     // 全拼前缀补全
    Initials,   // 声母简拼
    Segmented,  // 分词组合
    Mixed,      // 混拼
    Fuzzy,      // 模糊音
    Assoc,      // 联想词
    SingleChar, // 简拼逐字候选
    VMode,      // V 模式
}

public sealed class Candidate
{
    public required string Text { get; init; }
    public string Pinyin { get; init; } = "";
    public long Weight { get; init; }
    public CandidateSource Source { get; init; }
    public DictEntry? Entry { get; init; }

    public override string ToString() => Text;
}