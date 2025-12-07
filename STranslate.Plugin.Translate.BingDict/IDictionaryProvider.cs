using System.Threading;
using System.Threading.Tasks;

namespace STranslate.Plugin.Translate.BingDict;

/// <summary>
/// 抽象的词典数据提供者接口。实现可以是旧的 API（JSON） 或 HTML 抓取器。
/// </summary>
public interface IDictionaryProvider
{
    /// <summary>
    /// 查询单词并返回填充好的 DictionaryResult
    /// </summary>
    Task<DictionaryResult> LookupAsync(string word, IPluginContext context, CancellationToken cancellationToken = default);
}
