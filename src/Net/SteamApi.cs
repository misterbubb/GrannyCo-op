using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using BepInEx;
using Steamworks;

namespace GrannyCoop.Net
{
    /// <summary>
    /// The few Steam calls the mod needs, using the steam_api64.dll that the game has already loaded and initialised.
    /// The game pumps Steam's callbacks itself.
    /// </summary>
    internal static unsafe class SteamApi
    {
        private const int LobbyCreatedCallback = 513;
        private const int LobbyEnterCallback = 504;
        private const int LobbyJoinRequestedCallback = 333;

        private static IntPtr library;
        private static IntPtr joinRequestObject;
        private static RunCallback runCallback;
        private static RunCallResult runCallResult;
        private static GetCallbackSize getCallbackSize;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void RunCallback(IntPtr self, IntPtr data);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RunCallResult(IntPtr self, IntPtr data, byte failed, ulong call);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetCallbackSize(IntPtr self);

        /// <summary>The player accepted a lobby invite or picked "Join game" on a friend.</summary>
        public static event Action<ulong> JoinRequested;

        /// <summary>True once the game has connected to Steam, which happens in the main menu.</summary>
        public static bool Ready => library != IntPtr.Zero;

        /// <summary>Called every frame until Steam is available.</summary>
        public static void Prepare()
        {
            if (Ready || CSteamAPIContext.GetSteamMatchmaking() == IntPtr.Zero) return;
            library = NativeLibrary.Load(Path.Combine(Paths.GameDataPath, "Plugins", "x86_64", "steam_api64.dll"));
            RegisterJoinRequests();
            JoinFromCommandLine();
        }

        /// <summary>
        /// Steam passes the lobby on the command line when an invite is accepted while the game is closed.
        /// </summary>
        private static void JoinFromCommandLine()
        {
            string[] arguments = Environment.GetCommandLineArgs();
            int option = Array.IndexOf(arguments, "+connect_lobby");
            if (option >= 0 && option + 1 < arguments.Length && ulong.TryParse(arguments[option + 1], out ulong lobby))
                JoinRequested?.Invoke(lobby);
        }

        private static IntPtr Matchmaking => CSteamAPIContext.GetSteamMatchmaking();
        private static IntPtr Friends => CSteamAPIContext.GetSteamFriends();
        private static IntPtr Utils => CSteamAPIContext.GetSteamUtils();
        private static IntPtr Networking => CSteamAPIContext.GetSteamNetworking();

        private static void* Export(string name) => (void*)NativeLibrary.GetExport(library, "SteamAPI_" + name);

        public static string LocalName => Marshal.PtrToStringUTF8(
            ((delegate* unmanaged[Cdecl]<IntPtr, IntPtr>)Export("ISteamFriends_GetPersonaName"))(Friends));

        /// <param name="friendsCanJoin">False makes the lobby invite-only.</param>
        public static ulong CreateLobby(int maxPlayers, bool friendsCanJoin) =>
            ((delegate* unmanaged[Cdecl]<IntPtr, int, int, ulong>)Export("ISteamMatchmaking_CreateLobby"))(Matchmaking,
                LobbyType(friendsCanJoin), maxPlayers);

        public static void SetLobbyOpen(ulong lobby, bool friendsCanJoin) =>
            ((delegate* unmanaged[Cdecl]<IntPtr, ulong, int,
                byte>)Export("ISteamMatchmaking_SetLobbyType"))(Matchmaking, lobby, LobbyType(friendsCanJoin));

        private static int LobbyType(bool friendsCanJoin)
        {
            const int inviteOnly = 0, friendsOnly = 1;
            return friendsCanJoin ? friendsOnly : inviteOnly;
        }

        /// <summary>
        /// Lobbies of this game that friends are currently in. Steam leaves out invite-only lobbies.
        /// </summary>
        public static List<ulong> FriendLobbies()
        {
            const int regularFriends = 4, gameInfoSize = 24, lobbyOffset = 16;
            const ulong appBits = 0xFFFFFF;
            var friendAt =
                (delegate* unmanaged[Cdecl]<IntPtr, int, int, ulong>)Export("ISteamFriends_GetFriendByIndex");
            var playing =
                (delegate* unmanaged[Cdecl]<IntPtr, ulong, byte*, byte>)Export("ISteamFriends_GetFriendGamePlayed");
            ulong ownGame = ((delegate* unmanaged[Cdecl]<IntPtr, uint>)Export("ISteamUtils_GetAppID"))(Utils);
            int count = ((delegate* unmanaged[Cdecl]<IntPtr, int, int>)Export("ISteamFriends_GetFriendCount"))(Friends,
                regularFriends);
            byte* info = stackalloc byte[gameInfoSize];
            List<ulong> lobbies = new List<ulong>();
            for (int i = 0; i < count; i++)
            {
                new Span<byte>(info, gameInfoSize).Clear();
                if (playing(Friends, friendAt(Friends, i, regularFriends), info) == 0
                    || (*(ulong*)info & appBits) != ownGame)
                {
                    continue;
                }
                ulong lobby = *(ulong*)(info + lobbyOffset);
                if (lobby != 0) lobbies.Add(lobby);
            }
            return lobbies;
        }

        /// <summary>Requests the data of a lobby this player has not joined.</summary>
        public static void RequestLobbyData(ulong lobby) =>
            ((delegate* unmanaged[Cdecl]<IntPtr, ulong, byte>)Export("ISteamMatchmaking_RequestLobbyData"))(Matchmaking,
                lobby);

        /// <summary>Empty if the key does not exist or the data has not arrived yet.</summary>
        public static string LobbyData(ulong lobby, string key)
        {
            fixed (byte* name = Text(key))
                return Marshal.PtrToStringUTF8(((delegate* unmanaged[Cdecl]<IntPtr, ulong, byte*,
                    IntPtr>)Export("ISteamMatchmaking_GetLobbyData"))(Matchmaking, lobby, name)) ?? string.Empty;
        }

        public static void SetLobbyData(ulong lobby, string key, string value)
        {
            fixed (byte* name = Text(key), content = Text(value))
                ((delegate* unmanaged[Cdecl]<IntPtr, ulong, byte*, byte*,
                    byte>)Export("ISteamMatchmaking_SetLobbyData"))(Matchmaking, lobby, name, content);
        }

        private static byte[] Text(string text) => Encoding.UTF8.GetBytes(text + '\0');

        public static ulong JoinLobby(ulong lobby) =>
            ((delegate* unmanaged[Cdecl]<IntPtr, ulong, ulong>)Export("ISteamMatchmaking_JoinLobby"))(Matchmaking,
                lobby);

        public static void LeaveLobby(ulong lobby) =>
            ((delegate* unmanaged[Cdecl]<IntPtr, ulong, void>)Export("ISteamMatchmaking_LeaveLobby"))(Matchmaking,
                lobby);

        public static ulong LobbyOwner(ulong lobby) =>
            ((delegate* unmanaged[Cdecl]<IntPtr, ulong, ulong>)Export("ISteamMatchmaking_GetLobbyOwner"))(Matchmaking,
                lobby);

        public static bool IsLobbyMember(ulong lobby, ulong user)
        {
            int count = ((delegate* unmanaged[Cdecl]<IntPtr, ulong,
                int>)Export("ISteamMatchmaking_GetNumLobbyMembers"))(Matchmaking, lobby);
            var memberAt = (delegate* unmanaged[Cdecl]<IntPtr, ulong, int,
                ulong>)Export("ISteamMatchmaking_GetLobbyMemberByIndex");
            for (int i = 0; i < count; i++) if (memberAt(Matchmaking, lobby, i) == user) return true;
            return false;
        }

        public static void OpenInviteDialog(ulong lobby) =>
            ((delegate* unmanaged[Cdecl]<IntPtr, ulong,
                void>)Export("ISteamFriends_ActivateGameOverlayInviteDialog"))(Friends, lobby);

        /// <summary>Checks a pending CreateLobby call. Returns null while waiting and 0 if it failed.</summary>
        public static ulong? PollLobbyCreated(ulong call)
        {
            byte* result = stackalloc byte[16];
            if (!PollCall(call, result, 16, LobbyCreatedCallback, out bool failed)) return null;
            const int ok = 1;
            return failed || *(int*)result != ok ? 0 : *(ulong*)(result + 8);
        }

        /// <summary>Checks a pending JoinLobby call. Returns null while waiting and 0 if it failed.</summary>
        public static ulong? PollLobbyEntered(ulong call)
        {
            byte* result = stackalloc byte[24];
            if (!PollCall(call, result, 24, LobbyEnterCallback, out bool failed)) return null;
            const uint success = 1;
            return failed || *(uint*)(result + 16) != success ? 0 : *(ulong*)result;
        }

        public static void Send(ulong user, byte[] data, int length, bool reliable)
        {
            const int unreliableNoDelay = 1, reliableSend = 2;
            var send = (delegate* unmanaged[Cdecl]<IntPtr, ulong, byte*, uint, int, int,
                byte>)Export("ISteamNetworking_SendP2PPacket");
            fixed (byte* bytes =
                data) send(Networking, user, bytes, (uint)length, reliable ? reliableSend : unreliableNoDelay, 0);
        }

        public static bool TryReceive(ref byte[] buffer, out int length, out ulong sender)
        {
            uint size = 0, read = 0;
            ulong from = 0;
            length = 0;
            sender = 0;
            if (((delegate* unmanaged[Cdecl]<IntPtr, uint*, int,
                byte>)Export("ISteamNetworking_IsP2PPacketAvailable"))(Networking, &size, 0) == 0)
            {
                return false;
            }
            if (buffer.Length < size) buffer = new byte[size];
            var receive = (delegate* unmanaged[Cdecl]<IntPtr, byte*, uint, uint*, ulong*, int,
                byte>)Export("ISteamNetworking_ReadP2PPacket");
            fixed (byte* bytes = buffer)
                if (receive(Networking, bytes, size, &read, &from, 0) == 0) return false;
            length = (int)read;
            sender = from;
            return true;
        }

        public static void AcceptSession(ulong user) =>
            ((delegate* unmanaged[Cdecl]<IntPtr, ulong,
                byte>)Export("ISteamNetworking_AcceptP2PSessionWithUser"))(Networking, user);

        public static void CloseSession(ulong user) =>
            ((delegate* unmanaged[Cdecl]<IntPtr, ulong,
                byte>)Export("ISteamNetworking_CloseP2PSessionWithUser"))(Networking, user);

        private static bool PollCall(ulong call, byte* result, int size, int callback, out bool failed)
        {
            byte failure = 0;
            failed = false;
            if (((delegate* unmanaged[Cdecl]<IntPtr, ulong, byte*,
                byte>)Export("ISteamUtils_IsAPICallCompleted"))(Utils, call, &failure) == 0)
            {
                return false;
            }
            var fetch = (delegate* unmanaged[Cdecl]<IntPtr, ulong, byte*, int, int, byte*,
                byte>)Export("ISteamUtils_GetAPICallResult");
            failed = fetch(Utils, call, result, size, callback, &failure) == 0 || failure != 0;
            return true;
        }

        /// <summary>Builds the C++ object Steam calls back: a method table, a flags byte and the callback ID.</summary>
        private static void RegisterJoinRequests()
        {
            runCallback = (_, data) => JoinRequested?.Invoke((ulong)Marshal.ReadInt64(data));
            runCallResult = (_, data, _, _) => JoinRequested?.Invoke((ulong)Marshal.ReadInt64(data));
            getCallbackSize = _ => 16;

            IntPtr table = Marshal.AllocHGlobal(3 * IntPtr.Size);
            Marshal.WriteIntPtr(table, 0, Marshal.GetFunctionPointerForDelegate(runCallResult));
            Marshal.WriteIntPtr(table, IntPtr.Size, Marshal.GetFunctionPointerForDelegate(runCallback));
            Marshal.WriteIntPtr(table, 2 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate(getCallbackSize));

            joinRequestObject = Marshal.AllocHGlobal(16);
            Marshal.WriteInt64(joinRequestObject, 8, 0);
            Marshal.WriteIntPtr(joinRequestObject, table);
            Marshal.WriteInt32(joinRequestObject, 12, LobbyJoinRequestedCallback);
            ((delegate* unmanaged[Cdecl]<IntPtr, int, void>)Export("RegisterCallback"))(joinRequestObject,
                LobbyJoinRequestedCallback);
        }
    }
}
