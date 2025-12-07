using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace STranslate.Plugin.Translate.BingDict.Providers;

using STranslate.Plugin.Translate.BingDict;

public class BingApiProvider : IDictionaryProvider
{
    private const string URL = "https://cn.bing.com/api/v6/dictionarywords/search";

    public async Task<DictionaryResult> LookupAsync(string word, IPluginContext context, CancellationToken cancellationToken = default)
    {
        var result = new DictionaryResult();

        var option = new Options
        {
            QueryParams = new Dictionary<string, string>
            {
                { "q", word.ToLower() },
                { "appid", "371E7B2AF0F9B84EC491D731DF90A55719C7D209" },
                { "mkt", "zh-cn" },
                { "pname", "bingdict" }
            }
        };

        var response = await context.HttpService.GetAsync(URL, option, cancellationToken);

        // 使用 ParserUtils 来解析并填充 result
        var settings = context.LoadSettingStorage<Settings>();
        ParserUtils.ParseBingApiJson(response, result, settings);

        return result;
    }
}
