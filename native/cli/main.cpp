// 调试用命令行：加载词典查询候选，便于与旧版 .NET 引擎对比结果。
#include "../core/mp_engine.h"
#include "../core/mp_cell.h"
#include "../core/mp_string.h"
#include <cstdio>
#include <string>
#include <vector>

using namespace mp;

static void PrintCandidateList(const std::vector<Candidate>& list, size_t maxCount)
{
    size_t n = list.size() < maxCount ? list.size() : maxCount;
    for (size_t i = 0; i < n; i++)
    {
        if (i > 0) std::fputs(" ", stdout);
        std::printf("%zu.%s<%ls>", i + 1, WideToUtf8(list[i].text).c_str(), SourceName(list[i].source));
    }
    std::printf("\n");
}

int wmain(int argc, wchar_t** argv)
{
    SetConsoleOutputCP(CP_UTF8);
    if (argc < 4)
    {
        std::printf("usage: mengpin_cli <query|type|assoc> <dataDir> <input...>\n");
        return 2;
    }
    std::wstring cmd = argv[1];
    std::wstring dataDir = argv[2];
    std::wstring dictPath = JoinPath(dataDir, L"dict.tsv");
    if (!FileExistsW(dictPath)) dictPath = JoinPath(dataDir, L"MengPin.dict.tsv");

    wchar_t tmp[MAX_PATH];
    GetTempPathW(MAX_PATH, tmp);
    std::wstring userPath = std::wstring(tmp) + L"mengpin_cli_user.tsv";
    DeleteFileW(userPath.c_str());

    UserDictionary user(userPath);
    std::vector<CellEntry> cells = cell::LoadAll(JoinPath(dataDir, L"cells"));
    PinyinDictionary dict = PinyinDictionary::Load(dictPath, &user, &cells);
    ImeSettings settings;
    PinyinEngine engine(dict, user, settings);
    std::printf("loaded entries=%d\n", dict.EntryCount());

    for (int i = 3; i < argc; i++)
    {
        std::wstring warg = argv[i];
        std::string arg = WideToUtf8(warg);
        if (cmd == L"query")
        {
            auto list = engine.Query(arg);
            std::printf("[%s] (%zu) ", arg.c_str(), list.size());
            PrintCandidateList(list, 60);
        }
        else if (cmd == L"type")
        {
            engine.Cancel();
            for (char ch : arg) engine.Append(ch);
            std::printf("[type %s] Display=%s Corrected=%s Count=%zu Top=", arg.c_str(),
                        WideToUtf8(engine.DisplayBuffer()).c_str(),
                        engine.CorrectedInput().empty() ? "(none)" : engine.CorrectedInput().c_str(),
                        engine.Candidates().size());
            PrintCandidateList(engine.Candidates(), 5);
            engine.Cancel();
        }
        else if (cmd == L"assoc")
        {
            auto list = engine.Associate(warg, 20);
            std::printf("[assoc %s] (%zu) ", arg.c_str(), list.size());
            PrintCandidateList(list, 20);
        }
    }
    return 0;
}
