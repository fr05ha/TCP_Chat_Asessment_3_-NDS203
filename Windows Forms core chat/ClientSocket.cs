using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;

namespace Windows_Forms_Chat
{
    public enum ClientState
    {
        Login,
        Chatting,
        Playing
    }

    public class ClientSocket
    {
        //add other attributes to this, e.g username, what state the client is in etc
        public Socket socket;
        public const int BUFFER_SIZE = 2048;
        public byte[] buffer = new byte[BUFFER_SIZE];
        // username management fields
        public string username = null; // username for this client
        public bool isUsernameSet = false; // track if username has been successfully set
        // moderator system fields
        public bool isModerator = false; // track if this client is a moderator
        public bool isServer = false; // track if this client is the server host
        // client state management
        public ClientState state = ClientState.Login; // track client state (Login, Chatting, Playing)
        public int playerNumber = 0; // track player number in game (1 or 2, 0 if not playing)
    }
}
