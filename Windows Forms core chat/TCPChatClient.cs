using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Windows.Forms;

//reference: https://github.com/AbleOpus/NetworkingSamples/blob/master/MultiClient/Program.cs
namespace Windows_Forms_Chat
{
    public class TCPChatClient : TCPChatBase
    {
        //public static TCPChatClient tcpChatClient;
        public Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        public ClientSocket clientSocket = new ClientSocket();

        // client state management
        public ClientState state = ClientState.Login; // track client state
        public int playerNumber = 0; // track player number in game
        public TicTacToe gameBoard = new TicTacToe(); // game board on client
        public bool canMakeMove = false; // track if it's this client's turn

        public int serverPort;
        public string serverIP;


        public static TCPChatClient CreateInstance(int port, int serverPort, string serverIP, TextBox chatTextBox)
        {
            TCPChatClient tcp = null;
            //if port values are valid and ip worth attempting to join
            if (port > 0 && port < 65535 && 
                serverPort > 0 && serverPort < 65535 && 
                serverIP.Length > 0 &&
                chatTextBox != null)
            {
                tcp = new TCPChatClient();
                tcp.port = port;
                tcp.serverPort = serverPort;
                tcp.serverIP = serverIP;
                tcp.chatTextBox = chatTextBox;
                tcp.clientSocket.socket = tcp.socket;

            }

            return tcp;
        }

        public void ConnectToServer()
        {
            int attempts = 0;

            while (!socket.Connected)
            {
                try
                {
                    attempts++;
                    SetChat("Connection attempt " + attempts);
                    // Change IPAddress.Loopback to a remote IP to connect to a remote host.
                    socket.Connect(serverIP, serverPort);
                }
                catch (SocketException)
                {
                    chatTextBox.Text = "";
                }
            }

            //Console.Clear();
            AddToChat("Connected");
            //keep open thread for receiving data
            clientSocket.socket.BeginReceive(clientSocket.buffer, 0, ClientSocket.BUFFER_SIZE, SocketFlags.None, ReceiveCallback, clientSocket);
        }

        public void SendString(string text)
        {
            byte[] buffer = Encoding.ASCII.GetBytes(text);
            socket.Send(buffer, 0, buffer.Length, SocketFlags.None);
        }


        public void ReceiveCallback(IAsyncResult AR)
        {
            ClientSocket currentClientSocket = (ClientSocket)AR.AsyncState;

            int received;

            try
            {
                received = currentClientSocket.socket.EndReceive(AR);
            }
            catch (SocketException)
            {
                AddToChat("Client forcefully disconnected");
                // Don't shutdown because the socket may be disposed and its disconnected anyway.
                currentClientSocket.socket.Close();
                return;
            }
            //read bytes from packet
            byte[] recBuf = new byte[received];
            Array.Copy(currentClientSocket.buffer, recBuf, received);
            //convert to string so we can work with it
            string text = Encoding.ASCII.GetString(recBuf);
            Console.WriteLine("Received Text: " + text);

            // check if this is a username failure message that requires disconnection
            if (text.Contains("is already in use. Connection will be closed."))
            {
                AddToChat(text);
                AddToChat("Disconnecting due to username conflict...");
                // close the connection when username is already in use
                socket.Close();
                return;
            }

            // Handle state change messages from server
            if (text == "!player1")
            {
                state = ClientState.Playing;
                playerNumber = 1;
                gameBoard.playerTileType = TileType.cross;
                AddToChat("You are now Player 1 (X). Waiting for Player 2...");
            }
            else if (text == "!player2")
            {
                state = ClientState.Playing;
                playerNumber = 2;
                gameBoard.playerTileType = TileType.naught;
                AddToChat("You are now Player 2 (O). Game starting...");
            }
            else if (text.StartsWith("!board "))
            {
                // Update board state from server
                string boardString = text.Substring(7); // Remove "!board " prefix
                UpdateBoardFromServer(boardString);
            }
            else if (text == "!yourturn")
            {
                // Enable board for this player
                EnableBoardForTurn();
                AddToChat("It's your turn! Make a move.");
            }
            else if (text.StartsWith("!gameover"))
            {
                // Game ended
                string gameResult = text.Substring(10); // Remove "!gameover " prefix
                AddToChat("Game Over: " + gameResult);
                state = ClientState.Chatting;
                playerNumber = 0;
                DisableBoard();
            }
            else if (text.Contains("Registration successful") || text.Contains("Login successful"))
            {
                // Change state to Chatting after successful registration/login
                state = ClientState.Chatting;
                AddToChat(text);
            }
            else
            {
                //text is from server but could have been broadcast from the other clients
                AddToChat( text );
            }
            
            //we just received a message from this socket, better keep an ear out with another thread for the next one
            currentClientSocket.socket.BeginReceive(currentClientSocket.buffer, 0, ClientSocket.BUFFER_SIZE, SocketFlags.None, ReceiveCallback, currentClientSocket);
        }
        public void Close()
        {
            socket.Close();
        }

        // Update board state from server
        private void UpdateBoardFromServer(string boardString)
        {
            if (gameBoard != null)
            {
                gameBoard.StringToGrid(boardString);
            }
        }

        // Enable board for making a move
        private void EnableBoardForTurn()
        {
            canMakeMove = true;
            gameBoard.myTurn = true;
        }

        // Disable board
        private void DisableBoard()
        {
            canMakeMove = false;
            gameBoard.myTurn = false;
        }

        // Send move to server
        public void MakeMove(int index)
        {
            if (canMakeMove && state == ClientState.Playing)
            {
                string moveCommand = "!move " + index;
                SendString(moveCommand);
                canMakeMove = false;
                gameBoard.myTurn = false;
            }
        }
    }

}
