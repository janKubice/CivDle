#if NETSTANDARD2_1
namespace System.Runtime.CompilerServices;

/// <summary>
/// Značka, kterou překladač C# potřebuje pro <c>init</c> a <c>record</c>.
///
/// <para><b>Proč to tu je:</b> jádro se překládá i pro .NET Standard 2.1, aby
/// ho mohl používat Unity (docs/unity/02-architektura.md §3). Tam tenhle typ
/// v knihovně chybí — v .NET 5+ je součástí runtime. Překladači stačí, že typ
/// existuje; za běhu se nikde nepoužívá.</para>
/// </summary>
internal static class IsExternalInit
{
}
#endif
