// See https://aka.ms/new-console-template for more information

using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

class BasicSocketServer
{
    private TcpListener _server;
    private bool _isRunning;

    public BasicSocketServer(int port)
    {
        _server = new TcpListener(IPAddress.Any, port);
        _server.Start();
        _isRunning = true;

        Console.WriteLine($"Server started on port {port}");
    }

    public void StartListening()
    {
        try
        {
            while (_isRunning)
            {
                Console.WriteLine("Waiting for a connection...");
                TcpClient client = _server.AcceptTcpClient();
                Console.WriteLine("Client connected!");

                // Handle client in a separate thread
                Thread clientThread = new Thread(new ParameterizedThreadStart(HandleClient));
                clientThread.Start(client);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Server error: {ex.Message}");
        }
    }

    private void HandleClient(object obj)
    {
        TcpClient client = (TcpClient)obj;
        NetworkStream stream = client.GetStream();

        try
        {
            byte[] buffer = new byte[1024];
            int bytesRead;

            while ((bytesRead = stream.Read(buffer, 0, buffer.Length)) != 0)
            {
                string data = Encoding.UTF8.GetString(buffer, 0, bytesRead);
                Console.WriteLine($"Received: {data}");

                // Send acknowledgment back
                string response = $"ACK: {data}";
                byte[] responseBytes = Encoding.UTF8.GetBytes(response);
                stream.Write(responseBytes, 0, responseBytes.Length);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Client handling error: {ex.Message}");
        }
        finally
        {
            client.Close();
            Console.WriteLine("Client disconnected");
        }
    }

    public void Stop()
    {
        _isRunning = false;
        _server.Stop();
    }
}

class Program
{
    static void Main(string[] args)
    {
        BasicSocketServer server = new BasicSocketServer(8888);
        server.StartListening();
    }
}