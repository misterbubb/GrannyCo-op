
namespace GrannyCoop.Net
{
    public enum Msg : byte
    {
        // Lobby
        Join, Welcome, Refused, PlayerJoined, PlayerLeft, StartGame, ReturnToMenu, LobbyRules, LobbyRole,

        // Round
        SceneReady, RoundBegin, StatusChanged, DayEnded, TeamEscaped,

        // Players
        PlayerState, TakeItem, TakeRefused,

        // World
        WorldOps, Fields, Bodies, RemoteCall,

        // Enemies
        EnemyState, EnemyClaim, EnemyOwner, Noise,

        // Granny mode
        Struck, Chased, GivenAway, GrannyVoice, ClockStrikes, EscapeTimer, Sprayed,

        // Voice chat
        Voice,
    }
}
