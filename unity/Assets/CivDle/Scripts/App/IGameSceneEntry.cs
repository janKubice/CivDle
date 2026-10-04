namespace CivDle.App
{
    /// <summary>
    /// Vstupní bod scény: kořenový objekt scény, který převezme služby od
    /// <see cref="GameBootstrap"/>. Tak se do scény dostanou závislosti bez
    /// singletonů a bez hledání objektů po scéně.
    /// </summary>
    public interface IGameSceneEntry
    {
        /// <summary>Scéna je načtená a dostává, s čím má pracovat.</summary>
        void Enter(GameServices services, GameLaunch launch);
    }
}
