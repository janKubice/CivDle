using System.Runtime.CompilerServices;

// Testy sahají na pomocné vstupy obrazovek (stisk tlačítka bez myši), které
// do veřejného API nepatří.
[assembly: InternalsVisibleTo("CivDle.Tests.EditMode")]
[assembly: InternalsVisibleTo("CivDle.Tests.PlayMode")]
