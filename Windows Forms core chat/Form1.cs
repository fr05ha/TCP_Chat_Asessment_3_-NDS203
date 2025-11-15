using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;


//https://www.youtube.com/watch?v=xgLRe7QV6QI&ab_channel=HazardEditHazardEdit
namespace Windows_Forms_Chat
{
    public partial class Form1 : Form
    {
        TicTacToe ticTacToe = new TicTacToe();
        TCPChatServer server = null;
        TCPChatClient client = null;

        public Form1()
        {
            InitializeComponent();

        }
        
        public bool CanHostOrJoin()
        {
            if (server == null && client == null)
                return true;
            else
                return false;
        }

        private void HostButton_Click(object sender, EventArgs e)
        {
            if (CanHostOrJoin())
            {
                try
                {
                    int port = int.Parse(MyPortTextBox.Text);
                    server = TCPChatServer.createInstance(port, ChatTextBox);
                    //oh no, errors
                    if (server == null)
                        throw new Exception("Incorrect port value!");//thrown exceptions should exit the try and land in next catch

                    server.SetupServer();


                }
                catch (Exception ex)
                {
                    ChatTextBox.Text += "Error: " + ex ;
                    ChatTextBox.AppendText(Environment.NewLine);
                }
            }

        }

        private void JoinButton_Click(object sender, EventArgs e)
        {
            if (CanHostOrJoin())
            {
                try
                {
                    int port = int.Parse(MyPortTextBox.Text);
                    int serverPort = int.Parse(serverPortTextBox.Text);
                    client = TCPChatClient.CreateInstance(port, serverPort, ServerIPTextBox.Text, ChatTextBox);

                    if (client == null)
                        throw new Exception("Incorrect port value!");//thrown exceptions should exit the try and land in next catch

                    client.ConnectToServer();
                    
                    // Update client's game board buttons
                    UpdateClientGameBoard();

                }
                catch (Exception ex)
                {
                    client = null;
                    ChatTextBox.Text += "Error: " + ex;
                    ChatTextBox.AppendText(Environment.NewLine);
                }
            
            }
        }

        private void SendButton_Click(object sender, EventArgs e)
        {
            if (client != null)
                client.SendString(TypeTextBox.Text);
            else if (server != null)
            {
                // check if this is a command (starts with !) to process it separately
                if (TypeTextBox.Text.StartsWith("!"))
                {
                    // process as server command (not sent to chat)
                    server.ProcessServerCommand(TypeTextBox.Text);
                }
                else
                {
                    // send as regular message to all clients with "Admin" name
                    string messageWithAdmin = "[Admin]: " + TypeTextBox.Text;
                    server.SendToAll(messageWithAdmin, null);
                    // also display on server
                    server.AddToChat(messageWithAdmin);
                }
            }
            
            // clear the textbox after sending message
            TypeTextBox.Clear();
        }

        private void Form1_Load(object sender, EventArgs e)
        {
            //On form loaded - add buttons to local game board
            ticTacToe.buttons.Add(button1);
            ticTacToe.buttons.Add(button2);
            ticTacToe.buttons.Add(button3);
            ticTacToe.buttons.Add(button4);
            ticTacToe.buttons.Add(button5);
            ticTacToe.buttons.Add(button6);
            ticTacToe.buttons.Add(button7);
            ticTacToe.buttons.Add(button8);
            ticTacToe.buttons.Add(button9);
        }

        // Update client's game board buttons when client connects
        public void UpdateClientGameBoard()
        {
            if (client != null && client.gameBoard != null)
            {
                client.gameBoard.buttons.Clear();
                client.gameBoard.buttons.Add(button1);
                client.gameBoard.buttons.Add(button2);
                client.gameBoard.buttons.Add(button3);
                client.gameBoard.buttons.Add(button4);
                client.gameBoard.buttons.Add(button5);
                client.gameBoard.buttons.Add(button6);
                client.gameBoard.buttons.Add(button7);
                client.gameBoard.buttons.Add(button8);
                client.gameBoard.buttons.Add(button9);
                
                // Set player tile type based on player number
                if (client.playerNumber == 1)
                    client.gameBoard.playerTileType = TileType.cross;
                else if (client.playerNumber == 2)
                    client.gameBoard.playerTileType = TileType.naught;
            }
        }

        private void AttemptMove(int i)
        {
            // If client is connected and in playing state, send move to server
            if (client != null && client.state == ClientState.Playing && client.canMakeMove)
            {
                client.MakeMove(i);
            }
            // Otherwise, use local game (for testing or offline mode)
            else if (ticTacToe.myTurn)
            {
                bool validMove = ticTacToe.SetTile(i, ticTacToe.playerTileType);
                if (validMove)
                {
                    //tell server about it
                    //ticTacToe.myTurn = false;//call this too when ready with server
                }
                //example, do something similar from server
                GameState gs = ticTacToe.GetGameState();
                if (gs == GameState.crossWins)
                {
                    ChatTextBox.AppendText("X wins!");
                    ChatTextBox.AppendText(Environment.NewLine);
                    ticTacToe.ResetBoard();
                }
                if (gs == GameState.naughtWins)
                {
                    ChatTextBox.AppendText("O wins!");
                    ChatTextBox.AppendText(Environment.NewLine);
                    ticTacToe.ResetBoard();
                }
                if (gs == GameState.draw)
                {
                    ChatTextBox.AppendText("Draw!");
                    ChatTextBox.AppendText(Environment.NewLine);
                    ticTacToe.ResetBoard();
                }
            }
        }

        private void button1_Click(object sender, EventArgs e)
        {
            AttemptMove(0);
        }

        private void button2_Click(object sender, EventArgs e)
        {
            AttemptMove(1);
        }

        private void button3_Click(object sender, EventArgs e)
        {
            AttemptMove(2);
        }

        private void button4_Click(object sender, EventArgs e)
        {
            AttemptMove(3);
        }

        private void button5_Click(object sender, EventArgs e)
        {
            AttemptMove(4);
        }

        private void button6_Click(object sender, EventArgs e)
        {
            AttemptMove(5);
        }

        private void button7_Click(object sender, EventArgs e)
        {
            AttemptMove(6);
        }

        private void button8_Click(object sender, EventArgs e)
        {
            AttemptMove(7);
        }

        private void button9_Click(object sender, EventArgs e)
        {
            AttemptMove(8);
        }
    }
}
