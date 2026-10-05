using System.Runtime.CompilerServices;

// Testy synchronizátorů sahají na pohledy (BuildingView, PixelPart), které
// jinak nejsou veřejné — mimo World je nikdo nepotřebuje.
[assembly: InternalsVisibleTo("CivDle.Tests.EditMode")]
[assembly: InternalsVisibleTo("CivDle.Tests.PlayMode")]
