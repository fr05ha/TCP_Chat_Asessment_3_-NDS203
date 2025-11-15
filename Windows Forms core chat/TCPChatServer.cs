using System;
using System.Collections.Generic;
using System.Text;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Windows.Forms;
using System.Data;
using System.Data.SQLite;

//https://github.com/AbleOpus/NetworkingSamples/blob/master/MultiServer/Program.cs
namespace Windows_Forms_Chat
{
    public class TCPChatServer : TCPChatBase
    {
        
        public Socket serverSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        //connected clients
        public List<ClientSocket> clientSockets = new List<ClientSocket>();
        //database connection
        private SQLiteConnection dbConnection;
        //game state management
        private ClientSocket player1 = null; // first player in game
        private ClientSocket player2 = null; // second player in game
        private TicTacToe gameBoard = new TicTacToe(); // game board on server
        private int currentTurn = 1; // 1 for player1, 2 for player2

        public static TCPChatServer createInstance(int port, TextBox chatTextBox)
        {
            TCPChatServer tcp = null;
            //setup if port within range and valid chat box given
            if (port > 0 && port < 65535 && chatTextBox != null)
            {
                tcp = new TCPChatServer();
                tcp.port = port;
                tcp.chatTextBox = chatTextBox;

            }

            //return empty if user not enter useful details
            return tcp;
        }

        public void SetupServer()
        {
            chatTextBox.Text += "Setting up server...\n";
            
            // Initialize database connection and create Users table
            InitializeDatabase();
            
            serverSocket.Bind(new IPEndPoint(IPAddress.Any, port));
            serverSocket.Listen(0);
            //kick off thread to read connecting clients, when one connects, it'll call out AcceptCallback function
            serverSocket.BeginAccept(AcceptCallback, this);
            chatTextBox.Text += "Server setup complete\n";
        }

        private void InitializeDatabase()
        {
            try
            {
                // Create database file if it doesn't exist
                string dbPath = "chat_database.db";
                string connectionString = $"Data Source={dbPath};Version=3;";
                
                // Open database connection
                dbConnection = new SQLiteConnection(connectionString);
                dbConnection.Open();
                
                // Create Users table if it doesn't exist
                string createTableQuery = @"
                    CREATE TABLE IF NOT EXISTS Users (
                        ID INTEGER PRIMARY KEY AUTOINCREMENT,
                        Username TEXT NOT NULL UNIQUE,
                        Password TEXT,
                        Wins INTEGER DEFAULT 0,
                        Losses INTEGER DEFAULT 0,
                        Draws INTEGER DEFAULT 0
                    )";
                
                using (SQLiteCommand command = new SQLiteCommand(createTableQuery, dbConnection))
                {
                    command.ExecuteNonQuery();
                }
                
                AddToChat("Database initialized successfully. Users table created.");
            }
            catch (Exception ex)
            {
                AddToChat("Error initializing database: " + ex.Message);
            }
        }



        public void CloseAllSockets()
        {
            foreach (ClientSocket clientSocket in clientSockets)
            {
                clientSocket.socket.Shutdown(SocketShutdown.Both);
                clientSocket.socket.Close();
            }
            clientSockets.Clear();
            serverSocket.Close();
            
            // Close database connection
            if (dbConnection != null && dbConnection.State == ConnectionState.Open)
            {
                dbConnection.Close();
                dbConnection.Dispose();
            }
        }

        public void AcceptCallback(IAsyncResult AR)
        {
            Socket joiningSocket;

            try
            {
                joiningSocket = serverSocket.EndAccept(AR);
            }
            catch (ObjectDisposedException) // I cannot seem to avoid this (on exit when properly closing sockets)
            {
                return;
            }

            ClientSocket newClientSocket = new ClientSocket();
            newClientSocket.socket = joiningSocket;

            clientSockets.Add(newClientSocket);
            //start a thread to listen out for this new joining socket. Therefore there is a thread open for each client
            joiningSocket.BeginReceive(newClientSocket.buffer, 0, ClientSocket.BUFFER_SIZE, SocketFlags.None, ReceiveCallback, newClientSocket);
            AddToChat("Client connected, waiting for request...");

            //we finished this accept thread, better kick off another so more people can join
            serverSocket.BeginAccept(AcceptCallback, null);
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
                // Free game slot if player was in game
                if (player1 == currentClientSocket)
                {
                    // Notify player 2 if they exist
                    if (player2 != null)
                    {
                        try
                        {
                            byte[] gameEndData = Encoding.ASCII.GetBytes("!gameover Player1 disconnected. Game ended.");
                            player2.socket.Send(gameEndData);
                            player2.state = ClientState.Chatting;
                            player2.playerNumber = 0;
                        }
                        catch { }
                    }
                    player1 = null;
                    gameBoard.ResetBoard();
                    AddToChat("Player 1 left the game. Slot freed.");
                }
                else if (player2 == currentClientSocket)
                {
                    // Notify player 1 if they exist
                    if (player1 != null)
                    {
                        try
                        {
                            byte[] gameEndData = Encoding.ASCII.GetBytes("!gameover Player2 disconnected. Game ended.");
                            player1.socket.Send(gameEndData);
                            player1.state = ClientState.Chatting;
                            player1.playerNumber = 0;
                        }
                        catch { }
                    }
                    player2 = null;
                    gameBoard.ResetBoard();
                    AddToChat("Player 2 left the game. Slot freed.");
                }
                
                // Notify other clients about user leaving (if username was set) BEFORE removing from list
                if (currentClientSocket.isUsernameSet && !string.IsNullOrEmpty(currentClientSocket.username))
                {
                    string userLeftMessage = "User " + currentClientSocket.username + " left";
                    // Send notification to other clients before removing this client
                    foreach(ClientSocket c in clientSockets)
                    {
                        if(!c.socket.Equals(currentClientSocket.socket))
                        {
                            try
                            {
                                byte[] data = Encoding.ASCII.GetBytes(userLeftMessage);
                                c.socket.Send(data);
                            }
                            catch
                            {
                                // Ignore errors when notifying other clients
                            }
                        }
                    }
                    AddToChat("Notified all users: " + userLeftMessage);
                }
                
                AddToChat("User forcefully disconnected");
                // Don't shutdown because the socket may be disposed and its disconnected anyway.
                currentClientSocket.socket.Close();
                clientSockets.Remove(currentClientSocket);
                return;
            }

            byte[] recBuf = new byte[received];
            Array.Copy(currentClientSocket.buffer, recBuf, received);
            string text = Encoding.ASCII.GetString(recBuf);

            // Handle commands based on client state
            if (currentClientSocket.state == ClientState.Login)
            {
                // Handle login state commands
                if (text.ToLower().StartsWith("!register "))
                {
                    HandleRegister(currentClientSocket, text);
                }
                else if (text.ToLower().StartsWith("!login "))
                {
                    HandleLogin(currentClientSocket, text);
                }
                else if (text.ToLower() == "!commands")
                {
                    byte[] data = Encoding.ASCII.GetBytes("Login commands: !register [username] [password] !login [username] [password]");
                    currentClientSocket.socket.Send(data);
                    AddToChat("Client in login state requested commands");
                }
                else
                {
                    byte[] data = Encoding.ASCII.GetBytes("Please register or login first. Use !register [username] [password] or !login [username] [password]");
                    currentClientSocket.socket.Send(data);
                }
            }
            else if (text.ToLower() == "!commands") // Client requested commands
            {
                byte[] data = Encoding.ASCII.GetBytes("Commands are !commands !about !who !whisper !user [new_username] !roll [N] !mod [username] !kick [username] !mods !join !scores !exit");
                currentClientSocket.socket.Send(data);
                AddToChat("[" + (currentClientSocket.isUsernameSet ? currentClientSocket.username : "Unknown") + "] requested commands");
            }
            else if (text.ToLower() == "!who") // Client wants to see connected users
            {
                if (currentClientSocket.state == ClientState.Login)
                {
                    byte[] data = Encoding.ASCII.GetBytes("Please register or login first.");
                    currentClientSocket.socket.Send(data);
                }
                else if (currentClientSocket.isUsernameSet)
                {
                    //collect all connected usernames
                    string userList = "Connected users: ";
                    List<string> usernames = new List<string>();
                    
                    foreach (ClientSocket client in clientSockets)
                    {
                        if (client.isUsernameSet && !string.IsNullOrEmpty(client.username))
                        {
                            usernames.Add(client.username);
                        }
                    }
                    
                    //format user list or show message if no users
                    if (usernames.Count > 0)
                    {
                        userList += string.Join(", ", usernames);
                    }
                    else
                    {
                        userList += "No users currently connected";
                    }
                    
                    byte[] data = Encoding.ASCII.GetBytes(userList);
                currentClientSocket.socket.Send(data);
                    AddToChat("[" + currentClientSocket.username + "] requested user list: " + userList);
                }
                else
                {
                    byte[] data = Encoding.ASCII.GetBytes("You must set your username first with !username [your_username]");
                    currentClientSocket.socket.Send(data);
                    AddToChat("Client requested user list without username set");
                }
            }
            else if (text.ToLower() == "!about") // Client wants server information
            {
                string aboutMessage = "TCP Chat Server v1.0 - Created by Mikhail F. " +
                                    "Developed in 2025. Purpose: Multi-user chat application with TCP sockets, " +
                                    "username management, and real-time messaging capabilities.";
                
                byte[] data = Encoding.ASCII.GetBytes(aboutMessage);
                currentClientSocket.socket.Send(data);
                AddToChat("[" + (currentClientSocket.isUsernameSet ? currentClientSocket.username : "Unknown") + "] requested server information");
            }
            else if (text.ToLower() == "!scores") // Client wants to see all player scores
            {
                if (currentClientSocket.state == ClientState.Login)
                {
                    byte[] data = Encoding.ASCII.GetBytes("Please register or login first.");
                    currentClientSocket.socket.Send(data);
                }
                else if (currentClientSocket.isUsernameSet)
                {
                    string scoresMessage = GetPlayerScores();
                    byte[] data = Encoding.ASCII.GetBytes(scoresMessage);
                    currentClientSocket.socket.Send(data);
                    AddToChat("[" + currentClientSocket.username + "] requested player scores");
                }
                else
                {
                    byte[] data = Encoding.ASCII.GetBytes("Please register or login first.");
                    currentClientSocket.socket.Send(data);
                    AddToChat("Client requested scores without username set");
                }
            }
            else if (text.ToLower().StartsWith("!whisper ")) // Client wants to send private message
            {
                if (currentClientSocket.state == ClientState.Login)
                {
                    byte[] data = Encoding.ASCII.GetBytes("Please register or login first.");
                    currentClientSocket.socket.Send(data);
                }
                else if (currentClientSocket.isUsernameSet)
                {
                    string whisperText = text.Substring(9).Trim(); // Remove "!whisper " prefix
                    string[] parts = whisperText.Split(new char[] { ' ' }, 2);
                    
                    if (parts.Length < 2)
                    {
                        byte[] data = Encoding.ASCII.GetBytes("Usage: !whisper [username] [message]");
                        currentClientSocket.socket.Send(data);
                        AddToChat("[" + currentClientSocket.username + "] used incorrect whisper format");
                    }
                    else
                    {
                        string targetUsername = parts[0];
                        string message = parts[1];
                        
                        //find target user for private message
                        ClientSocket targetClient = null;
                        foreach (ClientSocket client in clientSockets)
                        {
                            if (client.isUsernameSet && client.username.Equals(targetUsername, StringComparison.OrdinalIgnoreCase))
                            {
                                targetClient = client;
                                break;
                            }
                        }
                        
                        if (targetClient != null)
                        {
                            //send whisper to target user only
                            string whisperMessage = "Whisper from " + currentClientSocket.username + ": " + message;
                            byte[] data = Encoding.ASCII.GetBytes(whisperMessage);
                            targetClient.socket.Send(data);
                            
                            //confirm to sender
                            string confirmMessage = "Whisper sent to " + targetUsername + ": " + message;
                            byte[] confirmData = Encoding.ASCII.GetBytes(confirmMessage);
                            currentClientSocket.socket.Send(confirmData);
                            
                            AddToChat("[" + currentClientSocket.username + "] whispered to [" + targetUsername + "]: " + message);
                        }
                        else
                        {
                            byte[] data = Encoding.ASCII.GetBytes("User '" + targetUsername + "' not found or not online");
                            currentClientSocket.socket.Send(data);
                            AddToChat("[" + currentClientSocket.username + "] tried to whisper to non-existent user: " + targetUsername);
                        }
                    }
                }
                else
                {
                    byte[] data = Encoding.ASCII.GetBytes("You must set your username first with !username [your_username]");
                    currentClientSocket.socket.Send(data);
                    AddToChat("Client attempted whisper without username set");
                }
            }
            else if (text.ToLower().StartsWith("!roll")) // Client wants to roll dice
            {
                if (currentClientSocket.state == ClientState.Login)
                {
                    byte[] data = Encoding.ASCII.GetBytes("Please register or login first.");
                    currentClientSocket.socket.Send(data);
                }
                else if (currentClientSocket.isUsernameSet)
                {
                    string rollText = text.Substring(5).Trim(); // Remove "!roll" prefix
                    int maxValue = 6; // Default to 6-sided die
                    
                    // Parse the number if provided
                    if (!string.IsNullOrEmpty(rollText))
                    {
                        if (int.TryParse(rollText, out int parsedValue) && parsedValue > 0)
                        {
                            maxValue = parsedValue;
                        }
                        else
                        {
                            byte[] data = Encoding.ASCII.GetBytes("Invalid number. Usage: !roll [N] where N is a positive integer");
                            currentClientSocket.socket.Send(data);
                            AddToChat("[" + currentClientSocket.username + "] used invalid roll format: " + rollText);
                            return;
                        }
                    }
                    
                    //generate random number for dice roll
                    Random random = new Random();
                    int result = random.Next(1, maxValue + 1);
                    
                    //create roll message and broadcast to all clients
                    string rollMessage = currentClientSocket.username + " rolled " + result + " (1.." + maxValue + ")";
                    SendToAll(rollMessage, currentClientSocket);
                    AddToChat("Notified all clients: " + rollMessage);
                }
                else
                {
                    byte[] data = Encoding.ASCII.GetBytes("You must set your username first with !username [your_username]");
                    currentClientSocket.socket.Send(data);
                    AddToChat("Client attempted roll without username set");
                }
            }
            else if (text.ToLower().StartsWith("!mod ")) // Server admin wants to promote/demote moderator
            {
                if (currentClientSocket.isUsernameSet)
                {
                    //check if user has moderator/admin rights to use !mod command
                    bool isServerAdmin = currentClientSocket.isModerator;
                    
                    if (!isServerAdmin)
                    {
                        byte[] data = Encoding.ASCII.GetBytes("Only server admin or moderators can use !mod command");
                        currentClientSocket.socket.Send(data);
                        AddToChat("[" + currentClientSocket.username + "] attempted mod command without admin privileges");
                        return;
                    }
                    string targetUsername = text.Substring(5).Trim(); // Remove "!mod " prefix
                    
                    if (string.IsNullOrEmpty(targetUsername))
                    {
                        byte[] data = Encoding.ASCII.GetBytes("Usage: !mod [username]");
                        currentClientSocket.socket.Send(data);
                        AddToChat("[" + currentClientSocket.username + "] used incorrect mod format");
                    }
                    else
                    {
                        // Find target user
                        ClientSocket targetClient = null;
                        foreach (ClientSocket client in clientSockets)
                        {
                            if (client.isUsernameSet && client.username.Equals(targetUsername, StringComparison.OrdinalIgnoreCase))
                            {
                                targetClient = client;
                                break;
                            }
                        }
                        
                        if (targetClient != null)
                        {
                            //toggle moderator status
                            if (targetClient.isModerator)
                            {
                                // demote moderator
                                targetClient.isModerator = false;
                                string demoteMessage = targetUsername + " has been demoted from moderator";
                                SendToAll(demoteMessage, null);
                                AddToChat("[" + currentClientSocket.username + "] demoted " + targetUsername + " from moderator");
                            }
                            else
                            {
                                // promote to moderator
                                targetClient.isModerator = true;
                                string promoteMessage = targetUsername + " has been promoted to moderator";
                                SendToAll(promoteMessage, null);
                                AddToChat("[" + currentClientSocket.username + "] promoted " + targetUsername + " to moderator");
                            }
                        }
                        else
                        {
                            byte[] data = Encoding.ASCII.GetBytes("User '" + targetUsername + "' not found or not online");
                            currentClientSocket.socket.Send(data);
                            AddToChat("[" + currentClientSocket.username + "] tried to mod non-existent user: " + targetUsername);
                        }
                    }
                }
                else
                {
                    byte[] data = Encoding.ASCII.GetBytes("You must set your username first with !username [your_username]");
                    currentClientSocket.socket.Send(data);
                    AddToChat("Client attempted mod command without username set");
                }
            }
            else if (text.ToLower() == "!kick") // Server admin or moderator wants to kick a user
            {
                if (currentClientSocket.isUsernameSet)
                {
                    // Check if this is the first user (server admin) or if they are a moderator
                    bool isServerAdmin = currentClientSocket.isModerator;
                    
                    if (!isServerAdmin)
                    {
                        byte[] data = Encoding.ASCII.GetBytes("Only server admin or moderators can use !kick command");
                        currentClientSocket.socket.Send(data);
                        AddToChat("[" + currentClientSocket.username + "] attempted kick command without admin privileges");
                    }
                    else
                    {
                        byte[] data = Encoding.ASCII.GetBytes("Usage: !kick [username]");
                        currentClientSocket.socket.Send(data);
                        AddToChat("[" + currentClientSocket.username + "] used kick command without target");
                    }
                }
                else
                {
                    byte[] data = Encoding.ASCII.GetBytes("You must set your username first with !username [your_username]");
                    currentClientSocket.socket.Send(data);
                    AddToChat("Client attempted kick without username set");
                }
            }
            else if (text.ToLower().StartsWith("!kick ")) // Server admin or moderator wants to kick a specific user
            {
                if (currentClientSocket.isUsernameSet)
                {
                    // check if user has moderator/admin rights to use !kick command
                    bool isServerAdmin = currentClientSocket.isModerator;
                    
                    if (!isServerAdmin)
                    {
                        byte[] data = Encoding.ASCII.GetBytes("Only server admin or moderators can use !kick command");
                        currentClientSocket.socket.Send(data);
                        AddToChat("[" + currentClientSocket.username + "] attempted kick command without admin privileges");
                        return;
                    }
                    string targetUsername = text.Substring(6).Trim(); // Remove "!kick " prefix
                    
                    if (string.IsNullOrEmpty(targetUsername))
                    {
                        byte[] data = Encoding.ASCII.GetBytes("Usage: !kick [username]");
                        currentClientSocket.socket.Send(data);
                        AddToChat("[" + currentClientSocket.username + "] used incorrect kick format");
                    }
                    else
                    {
                        // Find target user
                        ClientSocket targetClient = null;
                        foreach (ClientSocket client in clientSockets)
                        {
                            if (client.isUsernameSet && client.username.Equals(targetUsername, StringComparison.OrdinalIgnoreCase))
                            {
                                targetClient = client;
                                break;
                            }
                        }
                        
                        if (targetClient != null)
                        {
                            // prevent moderators from kicking other moderators
                            if (targetClient.isModerator)
                            {
                                byte[] data = Encoding.ASCII.GetBytes("Cannot kick another moderator");
                                currentClientSocket.socket.Send(data);
                                AddToChat("[" + currentClientSocket.username + "] tried to kick moderator " + targetUsername);
                            }
                            else
                            {
                                // Free game slot if kicked player was in game
                                if (player1 == targetClient)
                                {
                                    player1 = null;
                                    AddToChat("Player 1 was kicked. Slot freed.");
                                }
                                else if (player2 == targetClient)
                                {
                                    player2 = null;
                                    AddToChat("Player 2 was kicked. Slot freed.");
                                }
                                
                                // kick the user and notify all clients
                                string kickMessage = targetUsername + " has been kicked by " + currentClientSocket.username;
                                SendToAll(kickMessage, null);
                                AddToChat("[" + currentClientSocket.username + "] kicked " + targetUsername);
                                
                                // Disconnect the target client
                                targetClient.socket.Shutdown(SocketShutdown.Both);
                                targetClient.socket.Close();
                                clientSockets.Remove(targetClient);
                            }
                        }
                        else
                        {
                            byte[] data = Encoding.ASCII.GetBytes("User '" + targetUsername + "' not found or not online");
                            currentClientSocket.socket.Send(data);
                            AddToChat("[" + currentClientSocket.username + "] tried to kick non-existent user: " + targetUsername);
                        }
                    }
                }
                else if (currentClientSocket.isUsernameSet)
                {
                    byte[] data = Encoding.ASCII.GetBytes("You must be a moderator to use !kick command");
                    currentClientSocket.socket.Send(data);
                    AddToChat("[" + currentClientSocket.username + "] attempted kick without moderator privileges");
                }
                else
                {
                    byte[] data = Encoding.ASCII.GetBytes("You must set your username first with !username [your_username]");
                    currentClientSocket.socket.Send(data);
                    AddToChat("Client attempted kick without username set");
                }
            }
            else if (text.ToLower() == "!mods") // Client wants to see list of moderators
            {
                if (currentClientSocket.state == ClientState.Login)
                {
                    byte[] data = Encoding.ASCII.GetBytes("Please register or login first.");
                    currentClientSocket.socket.Send(data);
                }
                else if (currentClientSocket.isUsernameSet)
                {
                    //Collect all moderator usernames
                    string moderatorList = "Moderators: ";
                    List<string> moderators = new List<string>();
                    
                    foreach (ClientSocket client in clientSockets)
                    {
                        if (client.isUsernameSet && client.isModerator && !string.IsNullOrEmpty(client.username))
                        {
                            moderators.Add(client.username);
                        }
                    }
                    
                    //format moderator list or show message if no moderators
                    if (moderators.Count > 0)
                    {
                        moderatorList += string.Join(", ", moderators);
                    }
                    else
                    {
                        moderatorList += "No moderators currently online";
                    }
                    
                    byte[] data = Encoding.ASCII.GetBytes(moderatorList);
                    currentClientSocket.socket.Send(data);
                    AddToChat("[" + currentClientSocket.username + "] requested moderator list: " + moderatorList);
                }
                else
                {
                    byte[] data = Encoding.ASCII.GetBytes("You must set your username first with !username [your_username]");
                    currentClientSocket.socket.Send(data);
                    AddToChat("Client requested moderator list without username set");
                }
            }
            else if (text.ToLower().StartsWith("!move ")) // Client wants to make a move
            {
                if (currentClientSocket.state != ClientState.Playing)
                {
                    byte[] data = Encoding.ASCII.GetBytes("You must be in a game to make a move.");
                    currentClientSocket.socket.Send(data);
                    return;
                }
                
                // Check if it's this player's turn
                if ((currentTurn == 1 && currentClientSocket != player1) || 
                    (currentTurn == 2 && currentClientSocket != player2))
                {
                    byte[] data = Encoding.ASCII.GetBytes("It's not your turn. Please wait.");
                    currentClientSocket.socket.Send(data);
                    return;
                }
                
                // Parse move index
                string moveText = text.Substring(6).Trim();
                if (!int.TryParse(moveText, out int moveIndex) || moveIndex < 0 || moveIndex > 8)
                {
                    byte[] data = Encoding.ASCII.GetBytes("Invalid move. Use !move [0-8]");
                    currentClientSocket.socket.Send(data);
                    return;
                }
                
                // Check if move is valid (cell is empty)
                if (gameBoard.grid[moveIndex] != TileType.blank)
                {
                    byte[] data = Encoding.ASCII.GetBytes("That cell is already taken. Choose another.");
                    currentClientSocket.socket.Send(data);
                    return;
                }
                
                // Make the move
                TileType playerTile = (currentClientSocket.playerNumber == 1) ? TileType.cross : TileType.naught;
                gameBoard.SetTile(moveIndex, playerTile);
                
                // Broadcast updated board state to both players
                string boardState = "!board " + gameBoard.GridToString();
                byte[] boardData1 = Encoding.ASCII.GetBytes(boardState);
                player1.socket.Send(boardData1);
                byte[] boardData2 = Encoding.ASCII.GetBytes(boardState);
                player2.socket.Send(boardData2);
                
                // Check game state
                GameState gameState = gameBoard.GetGameState();
                
                if (gameState == GameState.crossWins)
                {
                    // Player 1 wins
                    // Update scores in database
                    UpdatePlayerScores(player1.username, player2.username, false);
                    
                    // Send results to players
                    string winMessage1 = "!gameover You won! " + player1.username + " wins! Returning to chat...";
                    string winMessage2 = "!gameover You lost! " + player1.username + " wins! Returning to chat...";
                    byte[] winData1 = Encoding.ASCII.GetBytes(winMessage1);
                    player1.socket.Send(winData1);
                    byte[] winData2 = Encoding.ASCII.GetBytes(winMessage2);
                    player2.socket.Send(winData2);
                    AddToChat("Game over: " + player1.username + " (Player 1) wins!");
                    
                    // Reset game and return players to Chatting state
                    gameBoard.ResetBoard();
                    player1.state = ClientState.Chatting;
                    player2.state = ClientState.Chatting;
                    player1.playerNumber = 0;
                    player2.playerNumber = 0;
                    player1 = null;
                    player2 = null;
                }
                else if (gameState == GameState.naughtWins)
                {
                    // Player 2 wins
                    // Update scores in database
                    UpdatePlayerScores(player2.username, player1.username, false);
                    
                    // Send results to players
                    string winMessage1 = "!gameover You lost! " + player2.username + " wins! Returning to chat...";
                    string winMessage2 = "!gameover You won! " + player2.username + " wins! Returning to chat...";
                    byte[] winData1 = Encoding.ASCII.GetBytes(winMessage1);
                    player1.socket.Send(winData1);
                    byte[] winData2 = Encoding.ASCII.GetBytes(winMessage2);
                    player2.socket.Send(winData2);
                    AddToChat("Game over: " + player2.username + " (Player 2) wins!");
                    
                    // Reset game and return players to Chatting state
                    gameBoard.ResetBoard();
                    player1.state = ClientState.Chatting;
                    player2.state = ClientState.Chatting;
                    player1.playerNumber = 0;
                    player2.playerNumber = 0;
                    player1 = null;
                    player2 = null;
                }
                else if (gameState == GameState.draw)
                {
                    // Draw
                    // Update scores in database
                    UpdatePlayerScores(player1.username, player2.username, true);
                    
                    // Send results to players
                    string drawMessage = "!gameover Draw! It's a tie! Returning to chat...";
                    byte[] drawData1 = Encoding.ASCII.GetBytes(drawMessage);
                    player1.socket.Send(drawData1);
                    byte[] drawData2 = Encoding.ASCII.GetBytes(drawMessage);
                    player2.socket.Send(drawData2);
                    AddToChat("Game over: Draw!");
                    
                    // Reset game and return players to Chatting state
                    gameBoard.ResetBoard();
                    player1.state = ClientState.Chatting;
                    player2.state = ClientState.Chatting;
                    player1.playerNumber = 0;
                    player2.playerNumber = 0;
                    player1 = null;
                    player2 = null;
                }
                else
                {
                    // Game continues - switch turn
                    currentTurn = (currentTurn == 1) ? 2 : 1;
                    
                    // Notify whose turn it is
                    if (currentTurn == 1)
                    {
                        byte[] turnData1 = Encoding.ASCII.GetBytes("!yourturn");
                        player1.socket.Send(turnData1);
                        AddToChat("It's " + player1.username + "'s turn (Player 1)");
                    }
                    else
                    {
                        byte[] turnData2 = Encoding.ASCII.GetBytes("!yourturn");
                        player2.socket.Send(turnData2);
                        AddToChat("It's " + player2.username + "'s turn (Player 2)");
                    }
                }
            }
            else if (text.ToLower() == "!join") // Client wants to join Tic-Tac-Toe game
            {
                if (currentClientSocket.state != ClientState.Chatting)
                {
                    byte[] data = Encoding.ASCII.GetBytes("You must be in Chatting state to join a game.");
                    currentClientSocket.socket.Send(data);
                    return;
                }
                
                // Check if there's a free spot
                if (player1 == null)
                {
                    // Assign as player 1
                    player1 = currentClientSocket;
                    currentClientSocket.playerNumber = 1;
                    currentClientSocket.state = ClientState.Playing;
                    
                    byte[] data = Encoding.ASCII.GetBytes("!player1");
                    currentClientSocket.socket.Send(data);
                    AddToChat("[" + currentClientSocket.username + "] joined game as Player 1");
                }
                else if (player2 == null)
                {
                    // Assign as player 2
                    player2 = currentClientSocket;
                    currentClientSocket.playerNumber = 2;
                    currentClientSocket.state = ClientState.Playing;
                    
                    byte[] data = Encoding.ASCII.GetBytes("!player2");
                    currentClientSocket.socket.Send(data);
                    AddToChat("[" + currentClientSocket.username + "] joined game as Player 2");
                    
                    // Start the game - reset board and notify players
                    gameBoard.ResetBoard();
                    currentTurn = 1; // Player 1 starts
                    
                    // Send initial board state to both players
                    string boardState = "!board " + gameBoard.GridToString();
                    byte[] boardData1 = Encoding.ASCII.GetBytes(boardState);
                    player1.socket.Send(boardData1);
                    byte[] boardData2 = Encoding.ASCII.GetBytes(boardState);
                    player2.socket.Send(boardData2);
                    
                    // Notify Player 1 it's their turn
                    byte[] turnData1 = Encoding.ASCII.GetBytes("!yourturn");
                    player1.socket.Send(turnData1);
                    AddToChat("Game started. " + player1.username + " (Player 1) goes first.");
                }
                else
                {
                    // Game is full
                    byte[] data = Encoding.ASCII.GetBytes("Game is full. Please wait for a spot to open.");
                    currentClientSocket.socket.Send(data);
                    AddToChat("[" + currentClientSocket.username + "] attempted to join full game");
                }
            }
            else if (text.ToLower().StartsWith("!user ")) // Client wants to change username
            {
                if (currentClientSocket.state == ClientState.Login)
                {
                    byte[] data = Encoding.ASCII.GetBytes("Please register or login first.");
                    currentClientSocket.socket.Send(data);
                }
                // Check if user has already set a username
                else if (!currentClientSocket.isUsernameSet)
                {
                    byte[] data = Encoding.ASCII.GetBytes("You must login first.");
                    currentClientSocket.socket.Send(data);
                    AddToChat("Client attempted to change username without login");
                }
                else
                {
                    string newUsername = text.Substring(6).Trim(); // Remove "!user " prefix
                    
                    if (string.IsNullOrEmpty(newUsername))
                    {
                        byte[] data = Encoding.ASCII.GetBytes("New username cannot be empty. Please try again with !user [new_username]");
                        currentClientSocket.socket.Send(data);
                        AddToChat("[" + currentClientSocket.username + "] attempted to set empty new username");
                    }
                    // prevent changing to the same username
                    else if (newUsername.Equals(currentClientSocket.username, StringComparison.OrdinalIgnoreCase))
                    {
                        byte[] data = Encoding.ASCII.GetBytes("New username is the same as your current username. No change needed.");
                        currentClientSocket.socket.Send(data);
                        AddToChat("[" + currentClientSocket.username + "] attempted to change to same username");
                    }
                    // check if new username is already in use
                    else if (IsUsernameInUse(newUsername))
                    {
                        byte[] data = Encoding.ASCII.GetBytes("Username '" + newUsername + "' is already in use. Please choose a different name.");
                        currentClientSocket.socket.Send(data);
                        AddToChat("[" + currentClientSocket.username + "] attempted to change to existing username: " + newUsername);
                    }
                    else
                    {
                        // Username change is successful
                        string oldUsername = currentClientSocket.username;
                        currentClientSocket.username = newUsername;
                        
                        byte[] data = Encoding.ASCII.GetBytes("Username changed from '" + oldUsername + "' to '" + newUsername + "' successfully!");
                        currentClientSocket.socket.Send(data);
                        AddToChat("[" + oldUsername + "] changed username to: " + newUsername);
                        
                        //notify all other clients about the username change
                        string usernameChangeMessage = oldUsername + " changed their name to " + newUsername;
                        SendToAll(usernameChangeMessage, currentClientSocket);
                        AddToChat("Notified all clients: " + usernameChangeMessage);
                    }
                }
            }
            else if (text.ToLower() == "!exit") // Client wants to exit gracefully
            {
                // Free game slot if player was in game
                if (player1 == currentClientSocket)
                {
                    // Notify player 2 if they exist
                    if (player2 != null)
                    {
                        try
                        {
                            byte[] gameEndData = Encoding.ASCII.GetBytes("!gameover Player1 disconnected. Game ended.");
                            player2.socket.Send(gameEndData);
                            player2.state = ClientState.Chatting;
                            player2.playerNumber = 0;
                        }
                        catch { }
                    }
                    player1 = null;
                    gameBoard.ResetBoard();
                    AddToChat("Player 1 left the game. Slot freed.");
                }
                else if (player2 == currentClientSocket)
                {
                    // Notify player 1 if they exist
                    if (player1 != null)
                    {
                        try
                        {
                            byte[] gameEndData = Encoding.ASCII.GetBytes("!gameover Player2 disconnected. Game ended.");
                            player1.socket.Send(gameEndData);
                            player1.state = ClientState.Chatting;
                            player1.playerNumber = 0;
                        }
                        catch { }
                    }
                    player2 = null;
                    gameBoard.ResetBoard();
                    AddToChat("Player 2 left the game. Slot freed.");
                }
                
                //notify other clients about user leaving (if username was set)
                if (currentClientSocket.isUsernameSet && !string.IsNullOrEmpty(currentClientSocket.username))
                {
                    string userLeftMessage = "User " + currentClientSocket.username + " left";
                    try
                    {
                        SendToAll(userLeftMessage, currentClientSocket);
                        AddToChat("Notified all clients: " + userLeftMessage);
                    }
                    catch
                    {
                        AddToChat("Error notifying clients about user leaving");
                    }
                }
                
                // Always Shutdown before closing
                currentClientSocket.socket.Shutdown(SocketShutdown.Both);
                currentClientSocket.socket.Close();
                clientSockets.Remove(currentClientSocket);
                AddToChat("Client disconnected");
                return;
            }
            else
            {
                // check if this is a command (starts with !) to prevent commands from being sent to chat
                if (text.StartsWith("!"))
                {
                    // This is a command, don't broadcast it as a regular message
                    byte[] data = Encoding.ASCII.GetBytes("Unknown command: " + text);
                    currentClientSocket.socket.Send(data);
                    AddToChat("[" + (currentClientSocket.isUsernameSet ? currentClientSocket.username : "Unknown") + "] used unknown command: " + text);
                }
                else
                {
                    // Only broadcast messages if in Chatting or Playing state
                    if (currentClientSocket.state == ClientState.Login)
                    {
                        byte[] data = Encoding.ASCII.GetBytes("Please register or login first. Use !register [username] [password] or !login [username] [password]");
                        currentClientSocket.socket.Send(data);
                    }
                    else if (currentClientSocket.isUsernameSet)
                    {
                        //normal message broadcast out to all clients with username
                        string messageWithUsername = "[" + currentClientSocket.username + "]: " + text;
                        
                        // Send to all clients
                        SendToAll(messageWithUsername, currentClientSocket);
                        
                        // also display on server with username
                        AddToChat(messageWithUsername);
                    }
                    else
                    {
                        // Tell client they need to login first
                        byte[] data = Encoding.ASCII.GetBytes("Please register or login first. Use !register [username] [password] or !login [username] [password]");
                        currentClientSocket.socket.Send(data);
                    }
                }
            }
            //we just received a message from this socket, better keep an ear out with another thread for the next one
            currentClientSocket.socket.BeginReceive(currentClientSocket.buffer, 0, ClientSocket.BUFFER_SIZE, SocketFlags.None, ReceiveCallback, currentClientSocket);
        }

        //error handling for disconnected clients during message sending
        public void SendToAll(string str, ClientSocket from)
        {
            //list to track clients that need to be removed
            List<ClientSocket> clientsToRemove = new List<ClientSocket>();
            
            foreach(ClientSocket c in clientSockets)
            {
                if(from == null || !from.socket.Equals(c))
                {
                    //try-catch block to handle disconnected clients
                    try
                {
                    byte[] data = Encoding.ASCII.GetBytes(str);
                    c.socket.Send(data);
                }
                    catch (SocketException)
                    {
                        // client disconnected
                        AddToChat("Client disconnected while sending message");
                        clientsToRemove.Add(c);
                    }
                    catch (ObjectDisposedException)
                    {
                        //socket was disposed
                        AddToChat("Client socket was disposed");
                        clientsToRemove.Add(c);
                    }
                }
            }
            
            //remove disconnected clients from the list
            foreach(ClientSocket clientToRemove in clientsToRemove)
            {
                try
                {
                    clientToRemove.socket.Close();
                }
                catch { } // Ignore errors when closing
                clientSockets.Remove(clientToRemove);
            }
        }

        // Handle user registration
        private void HandleRegister(ClientSocket client, string text)
        {
            try
            {
                string[] parts = text.Substring(10).Trim().Split(new char[] { ' ' }, 2);
                
                if (parts.Length < 2 || string.IsNullOrEmpty(parts[0]) || string.IsNullOrEmpty(parts[1]))
                {
                    byte[] data = Encoding.ASCII.GetBytes("Usage: !register [username] [password]");
                    client.socket.Send(data);
                    AddToChat("Client used incorrect register format");
                    return;
                }
                
                string username = parts[0];
                string password = parts[1];
                
                // Check if username already exists in database
                string checkQuery = "SELECT COUNT(*) FROM Users WHERE Username = @username";
                using (SQLiteCommand command = new SQLiteCommand(checkQuery, dbConnection))
                {
                    command.Parameters.AddWithValue("@username", username);
                    long count = (long)command.ExecuteScalar();
                    
                    if (count > 0)
                    {
                        byte[] data = Encoding.ASCII.GetBytes("Username already exists. Please use !login or choose a different username.");
                        client.socket.Send(data);
                        AddToChat("Client attempted to register existing username: " + username);
                        return;
                    }
                }
                
                // Insert new user into database
                string insertQuery = "INSERT INTO Users (Username, Password, Wins, Losses, Draws) VALUES (@username, @password, 0, 0, 0)";
                using (SQLiteCommand command = new SQLiteCommand(insertQuery, dbConnection))
                {
                    command.Parameters.AddWithValue("@username", username);
                    command.Parameters.AddWithValue("@password", password);
                    command.ExecuteNonQuery();
                }
                
                // Set client username and change state to Chatting
                client.username = username;
                client.isUsernameSet = true;
                client.state = ClientState.Chatting;
                
                byte[] successData = Encoding.ASCII.GetBytes("Registration successful! Welcome " + username);
                client.socket.Send(successData);
                AddToChat("Client registered: " + username);
                
                // Notify all other clients about the new user
                string newUserMessage = "New User " + username + " joined";
                SendToAll(newUserMessage, client);
                AddToChat("Notified all clients: " + newUserMessage);
            }
            catch (Exception ex)
            {
                byte[] data = Encoding.ASCII.GetBytes("Registration failed: " + ex.Message);
                client.socket.Send(data);
                AddToChat("Registration error: " + ex.Message);
            }
        }

        // Handle user login
        private void HandleLogin(ClientSocket client, string text)
        {
            try
            {
                string[] parts = text.Substring(7).Trim().Split(new char[] { ' ' }, 2);
                
                if (parts.Length < 2 || string.IsNullOrEmpty(parts[0]) || string.IsNullOrEmpty(parts[1]))
                {
                    byte[] data = Encoding.ASCII.GetBytes("Usage: !login [username] [password]");
                    client.socket.Send(data);
                    AddToChat("Client used incorrect login format");
                    return;
                }
                
                string username = parts[0];
                string password = parts[1];
                
                // Check if username and password match in database
                string checkQuery = "SELECT COUNT(*) FROM Users WHERE Username = @username AND Password = @password";
                using (SQLiteCommand command = new SQLiteCommand(checkQuery, dbConnection))
                {
                    command.Parameters.AddWithValue("@username", username);
                    command.Parameters.AddWithValue("@password", password);
                    long count = (long)command.ExecuteScalar();
                    
                    if (count == 0)
                    {
                        byte[] data = Encoding.ASCII.GetBytes("Invalid username or password. Please try again.");
                        client.socket.Send(data);
                        AddToChat("Client failed login attempt: " + username);
                        return;
                    }
                }
                
                // Check if username is already in use by another connected client
                if (IsUsernameInUse(username))
                {
                    byte[] data = Encoding.ASCII.GetBytes("Username is already in use by another client. Connection will be closed.");
                    client.socket.Send(data);
                    AddToChat("Client attempted to login with username already in use: " + username);
                    
                    client.socket.Shutdown(SocketShutdown.Both);
                    client.socket.Close();
                    clientSockets.Remove(client);
                    return;
                }
                
                // Set client username and change state to Chatting
                client.username = username;
                client.isUsernameSet = true;
                client.state = ClientState.Chatting;
                
                byte[] successData = Encoding.ASCII.GetBytes("Login successful! Welcome back " + username);
                client.socket.Send(successData);
                AddToChat("Client logged in: " + username);
                
                // Notify all other clients about the new user
                string newUserMessage = "New User " + username + " joined";
                SendToAll(newUserMessage, client);
                AddToChat("Notified all clients: " + newUserMessage);
            }
            catch (Exception ex)
            {
                byte[] data = Encoding.ASCII.GetBytes("Login failed: " + ex.Message);
                client.socket.Send(data);
                AddToChat("Login error: " + ex.Message);
            }
        }

        // Update player scores in database after game ends
        private void UpdatePlayerScores(string winnerUsername, string loserUsername, bool isDraw)
        {
            try
            {
                if (isDraw)
                {
                    // Both players get a draw
                    string updateDrawQuery = "UPDATE Users SET Draws = Draws + 1 WHERE Username = @username";
                    
                    using (SQLiteCommand command1 = new SQLiteCommand(updateDrawQuery, dbConnection))
                    {
                        command1.Parameters.AddWithValue("@username", winnerUsername);
                        command1.ExecuteNonQuery();
                    }
                    
                    using (SQLiteCommand command2 = new SQLiteCommand(updateDrawQuery, dbConnection))
                    {
                        command2.Parameters.AddWithValue("@username", loserUsername);
                        command2.ExecuteNonQuery();
                    }
                    
                    AddToChat("Updated scores: " + winnerUsername + " and " + loserUsername + " both got a draw.");
                }
                else
                {
                    // Winner gets a win, loser gets a loss
                    string updateWinQuery = "UPDATE Users SET Wins = Wins + 1 WHERE Username = @username";
                    string updateLossQuery = "UPDATE Users SET Losses = Losses + 1 WHERE Username = @username";
                    
                    using (SQLiteCommand winCommand = new SQLiteCommand(updateWinQuery, dbConnection))
                    {
                        winCommand.Parameters.AddWithValue("@username", winnerUsername);
                        winCommand.ExecuteNonQuery();
                    }
                    
                    using (SQLiteCommand lossCommand = new SQLiteCommand(updateLossQuery, dbConnection))
                    {
                        lossCommand.Parameters.AddWithValue("@username", loserUsername);
                        lossCommand.ExecuteNonQuery();
                    }
                    
                    AddToChat("Updated scores: " + winnerUsername + " got a win, " + loserUsername + " got a loss.");
                }
            }
            catch (Exception ex)
            {
                AddToChat("Error updating player scores: " + ex.Message);
            }
        }

        // Get all player scores from database, sorted from highest to lowest
        private string GetPlayerScores()
        {
            try
            {
                // Use tuples to hold player score data
                List<(string Username, int Wins, int Losses, int Draws)> scores = new List<(string, int, int, int)>();
                
                // Get all players from database
                string selectQuery = "SELECT Username, Wins, Losses, Draws FROM Users ORDER BY Wins DESC, Losses ASC, Draws DESC";
                using (SQLiteCommand command = new SQLiteCommand(selectQuery, dbConnection))
                {
                    using (SQLiteDataReader reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            scores.Add((
                                reader["Username"].ToString(),
                                Convert.ToInt32(reader["Wins"]),
                                Convert.ToInt32(reader["Losses"]),
                                Convert.ToInt32(reader["Draws"])
                            ));
                        }
                    }
                }
                
                // Build scores message
                if (scores.Count == 0)
                {
                    return "No player scores found in database.";
                }
                
                StringBuilder scoresMessage = new StringBuilder();
                
                foreach (var score in scores)
                {
                    scoresMessage.AppendLine(score.Username + " - Wins: " + score.Wins + ", Losses: " + score.Losses + ", Draws: " + score.Draws);
                }
                
                return scoresMessage.ToString().TrimEnd();
            }
            catch (Exception ex)
            {
                AddToChat("Error retrieving player scores: " + ex.Message);
                return "Error retrieving player scores: " + ex.Message;
            }
        }

        // check if username is already in use
        private bool IsUsernameInUse(string username)
        {
            foreach (ClientSocket client in clientSockets)
            {
                if (client.isUsernameSet && client.username != null && 
                    client.username.Equals(username, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        //process commands from server interface (not from client socket)
        public void ProcessServerCommand(string command)
        {
            // Create a dummy client socket for server commands
            ClientSocket serverClient = new ClientSocket();
            serverClient.isUsernameSet = true;
            serverClient.username = "Server";
            serverClient.isModerator = true; // Server always has admin rights
            
            // Process the command as if it came from a client
            ProcessCommand(command, serverClient);
        }

        //process commands without socket operations (for server interface)
        private void ProcessCommand(string text, ClientSocket currentClientSocket)
        {
            // This is a copy of the command processing logic from ReceiveCallback
            // but without the socket operations
            
            if (text.ToLower() == "!commands")
            {
                AddToChat("[" + (currentClientSocket.isUsernameSet ? currentClientSocket.username : "Unknown") + "] requested commands");
            }
            else if (text.ToLower() == "!who")
            {
                if (currentClientSocket.isUsernameSet)
                {
                    string userList = "Connected users: ";
                    List<string> usernames = new List<string>();
                    
                    foreach (ClientSocket client in clientSockets)
                    {
                        if (client.isUsernameSet && !string.IsNullOrEmpty(client.username))
                        {
                            usernames.Add(client.username);
                        }
                    }
                    
                    if (usernames.Count > 0)
                    {
                        userList += string.Join(", ", usernames);
                    }
                    else
                    {
                        userList += "No users currently connected";
                    }
                    
                    AddToChat("[" + currentClientSocket.username + "] requested user list: " + userList);
                }
            }
            else if (text.ToLower() == "!about")
            {
                AddToChat("[" + (currentClientSocket.isUsernameSet ? currentClientSocket.username : "Unknown") + "] requested server information");
            }
            else if (text.ToLower() == "!scores")
            {
                if (currentClientSocket.isUsernameSet)
                {
                    string scoresMessage = GetPlayerScores();
                    AddToChat("[" + currentClientSocket.username + "] requested player scores:\n" + scoresMessage);
                }
                else
                {
                    AddToChat("Server requested scores (no username set)");
                }
            }
            else if (text.ToLower().StartsWith("!whisper "))
            {
                if (currentClientSocket.isUsernameSet)
                {
                    string whisperText = text.Substring(9).Trim();
                    string[] parts = whisperText.Split(new char[] { ' ' }, 2);
                    
                    if (parts.Length < 2)
                    {
                        AddToChat("[" + currentClientSocket.username + "] used incorrect whisper format");
                    }
                    else
                    {
                        string targetUsername = parts[0];
                        string message = parts[1];
                        
                        ClientSocket targetClient = null;
                        foreach (ClientSocket client in clientSockets)
                        {
                            if (client.isUsernameSet && client.username.Equals(targetUsername, StringComparison.OrdinalIgnoreCase))
                            {
                                targetClient = client;
                                break;
                            }
                        }
                        
                        if (targetClient != null)
                        {
                            string whisperMessage = "Whisper from " + currentClientSocket.username + ": " + message;
                            byte[] data = Encoding.ASCII.GetBytes(whisperMessage);
                            targetClient.socket.Send(data);
                            
                            AddToChat("[" + currentClientSocket.username + "] whispered to [" + targetUsername + "]: " + message);
                        }
                        else
                        {
                            AddToChat("[" + currentClientSocket.username + "] tried to whisper to non-existent user: " + targetUsername);
                        }
                    }
                }
            }
            else if (text.ToLower().StartsWith("!roll"))
            {
                if (currentClientSocket.isUsernameSet)
                {
                    string rollText = text.Substring(5).Trim();
                    int maxValue = 6;
                    
                    if (!string.IsNullOrEmpty(rollText))
                    {
                        if (int.TryParse(rollText, out int parsedValue) && parsedValue > 0)
                        {
                            maxValue = parsedValue;
                        }
                        else
                        {
                            AddToChat("[" + currentClientSocket.username + "] used invalid roll format: " + rollText);
                            return;
                        }
                    }
                    
                    Random random = new Random();
                    int result = random.Next(1, maxValue + 1);
                    string rollMessage = currentClientSocket.username + " rolled " + result + " (1.." + maxValue + ")";
                    
                    SendToAll(rollMessage, currentClientSocket);
                    AddToChat("Notified all clients: " + rollMessage);
                }
            }
            else if (text.ToLower().StartsWith("!mod "))
            {
                if (currentClientSocket.isUsernameSet && currentClientSocket.isModerator)
                {
                    string targetUsername = text.Substring(5).Trim();
                    
                    if (string.IsNullOrEmpty(targetUsername))
                    {
                        AddToChat("[" + currentClientSocket.username + "] used incorrect mod format");
                    }
                    else
                    {
                        ClientSocket targetClient = null;
                        foreach (ClientSocket client in clientSockets)
                        {
                            if (client.isUsernameSet && client.username.Equals(targetUsername, StringComparison.OrdinalIgnoreCase))
                            {
                                targetClient = client;
                                break;
                            }
                        }
                        
                        if (targetClient != null)
                        {
                            if (targetClient.isModerator)
                            {
                                targetClient.isModerator = false;
                                string demoteMessage = targetUsername + " has been demoted from moderator";
                                SendToAll(demoteMessage, null);
                                AddToChat("[" + currentClientSocket.username + "] demoted " + targetUsername + " from moderator");
                            }
                            else
                            {
                                targetClient.isModerator = true;
                                string promoteMessage = targetUsername + " has been promoted to moderator";
                                SendToAll(promoteMessage, null);
                                AddToChat("[" + currentClientSocket.username + "] promoted " + targetUsername + " to moderator");
                            }
                        }
                        else
                        {
                            AddToChat("[" + currentClientSocket.username + "] tried to mod non-existent user: " + targetUsername);
                        }
                    }
                }
            }
            else if (text.ToLower().StartsWith("!kick "))
            {
                if (currentClientSocket.isUsernameSet && currentClientSocket.isModerator)
                {
                    string targetUsername = text.Substring(6).Trim();
                    
                    if (string.IsNullOrEmpty(targetUsername))
                    {
                        AddToChat("[" + currentClientSocket.username + "] used incorrect kick format");
                    }
                    else
                    {
                        ClientSocket targetClient = null;
                        foreach (ClientSocket client in clientSockets)
                        {
                            if (client.isUsernameSet && client.username.Equals(targetUsername, StringComparison.OrdinalIgnoreCase))
                            {
                                targetClient = client;
                                break;
                            }
                        }
                        
                        if (targetClient != null)
                        {
                            if (targetClient.isModerator)
                            {
                                AddToChat("[" + currentClientSocket.username + "] tried to kick moderator " + targetUsername);
                            }
                            else
                            {
                                string kickMessage = targetUsername + " has been kicked by " + currentClientSocket.username;
                                SendToAll(kickMessage, null);
                                AddToChat("[" + currentClientSocket.username + "] kicked " + targetUsername);
                                
                                targetClient.socket.Shutdown(SocketShutdown.Both);
                                targetClient.socket.Close();
                                clientSockets.Remove(targetClient);
                            }
                        }
                        else
                        {
                            AddToChat("[" + currentClientSocket.username + "] tried to kick non-existent user: " + targetUsername);
                        }
                    }
                }
            }
            else if (text.ToLower() == "!mods")
            {
                if (currentClientSocket.isUsernameSet)
                {
                    string moderatorList = "Moderators: ";
                    List<string> moderators = new List<string>();
                    
                    foreach (ClientSocket client in clientSockets)
                    {
                        if (client.isUsernameSet && client.isModerator && !string.IsNullOrEmpty(client.username))
                        {
                            moderators.Add(client.username);
                        }
                    }
                    
                    if (moderators.Count > 0)
                    {
                        moderatorList += string.Join(", ", moderators);
                    }
                    else
                    {
                        moderatorList += "No moderators currently online";
                    }
                    
                    AddToChat("[" + currentClientSocket.username + "] requested moderator list: " + moderatorList);
                }
            }
            else if (text.StartsWith("!"))
            {
                AddToChat("[" + (currentClientSocket.isUsernameSet ? currentClientSocket.username : "Unknown") + "] used unknown command: " + text);
            }
            else
            {
                // Regular message from server
                if (currentClientSocket.isUsernameSet)
                {
                    string messageWithUsername = "[" + currentClientSocket.username + "]: " + text;
                    SendToAll(messageWithUsername, currentClientSocket);
                    AddToChat(messageWithUsername);
                }
            }
        }

        
    }
}
