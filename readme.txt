The provided project is a Windows Forms semi completed TCP Sockets Chat project. 

How To Run the Project
========================
Host Server:
If you open the project in Visual Studio and run it, choose to Host Server. 
Host Client(s):
In the project folder, navigate to Windows Forms core chat\bin\Debug\net8.0-windows7.0 folder and run Windows Forms core chat.exe and click Join Server. 

Clients should be able to type messages to the server and the server can broadcast those messages to all clients.

The Project
============
In Visual Studio if you open Form1.cs it should open the Windows Forms designer. If you right click textboxes or buttons you can see that they have a name property which is how we can access them via code. Take note of the main ui elements names here.

If you right click Form1.cs in the solution explorer you can 'View Code'. Explore the code and try to understand it.

The server creates an asynchronous task(thread) to keep listening for joining clients. If a client joins, a new thread is created to start listening for incoming messages from that client. So in total, the server has the main thread the UI runs on, the listening to joining client threads and as many extra threads running for joined clients sending messages in.

You will need to work through the code to work out where and how to add to it.

The Tic-Tac-Toe board is for the final assignment and only works for Cross player but detects wins and resets the board.



Extendent instructions from Mikhail F. for Daniel W. for Assessment2 review
++++=======================================================================

 To better check how everything works its good to run at least 4 instances of the project (for !whisper command)
1. First of all at instance #1 you should Host Server (just by pressing button) (I changed My Port and Server Port parameters from 6666 to 5050 as it was issues on my PC)
This instance become server admin , can see and control everything happens on Server 

2. Then Users from other instances can join now (just by pressing join button). After joining each user must identify himself 
by sending in chat  !username command   (f.e.  "!username Bob" ) add at least 3 users for full check (specially for !whisper command) 

3. When all users are connected, u can start checking all commands:

!commands - list with all commands from this chat 

!who - list with all users in chat 

!whisper 'name' 'message' - sent message directly from user A to B, not to the chat room (f.e. !whisper Bob Hey mate) . Reminder , Server Admin see ALL mesages

!user 'new name' - change user name (f.e. !user Kate ) u receive message Username changed from 'Bob' to 'Kate' successfully!
 all users receive notification : Bob changed their name to Kate 

!roll 'n' - rolled any number from 1 to n (f.e. !roll 6 ), everyone will receive notification 'Kate rolled 2 (1..6)'

!mod 'name' (for admin or moderator only) - give/take moderator permision

!kick 'name' (for admin or moderator only) - kick user from chat 

!mods - list with all moderators

!exit - leave chat room 