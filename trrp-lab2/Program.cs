using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using Npgsql;
using trrp_lab2;

class MovieDBServer
{
    private TcpListener _server;
    private bool _isRunning;
    private string _connectionString;
    private List<DenormalizedTvShow> _denormalizedData = [];
    private string ReceiveMessage(NetworkStream stream)
    {
        // Read length prefix (4 bytes)
        byte[] lengthBuffer = new byte[4];
        int bytesRead = stream.Read(lengthBuffer, 0, 4);
        if (bytesRead == 0) return null; // Client disconnected

        if (bytesRead != 4)
            throw new Exception("Invalid length prefix received");

        // Convert bytes to length (big-endian)
        int messageLength = (lengthBuffer[0] << 24) | (lengthBuffer[1] << 16) |
                           (lengthBuffer[2] << 8) | lengthBuffer[3];

        // Read the actual message
        byte[] messageBuffer = new byte[messageLength];
        int totalBytesRead = 0;

        while (totalBytesRead < messageLength)
        {
            bytesRead = stream.Read(messageBuffer, totalBytesRead,
                                   messageLength - totalBytesRead);
            if (bytesRead == 0)
                throw new Exception("Connection lost while reading message");
            totalBytesRead += bytesRead;
        }

        return Encoding.UTF8.GetString(messageBuffer);
    }

    private void SendMessage(NetworkStream stream, string message)
    {
        byte[] messageBytes = Encoding.UTF8.GetBytes(message);

        // Create length prefix (4 bytes, big-endian)
        byte[] lengthPrefix = new byte[4];
        lengthPrefix[0] = (byte)(messageBytes.Length >> 24);
        lengthPrefix[1] = (byte)(messageBytes.Length >> 16);
        lengthPrefix[2] = (byte)(messageBytes.Length >> 8);
        lengthPrefix[3] = (byte)messageBytes.Length;

        // Send length prefix + message
        stream.Write(lengthPrefix, 0, 4);
        stream.Write(messageBytes, 0, messageBytes.Length);
    }

    public MovieDBServer(int port, string pgConnectionString)
    {
        _server = new TcpListener(IPAddress.Any, port);
        _server.Start();
        _isRunning = true;
        _connectionString = pgConnectionString;

        Console.WriteLine($"Movie DB Server started on port {port}");
        InitializePostgreSQL();
    }

    private void InitializePostgreSQL()
    {
        try
        {
            using var connection = new NpgsqlConnection(_connectionString);
            connection.Open();

            var cmd = connection.CreateCommand();

            cmd.CommandText = @"
                DROP TABLE IF EXISTS m2m_episode_character CASCADE;          
                DROP TABLE IF EXISTS episode CASCADE;          
                DROP TABLE IF EXISTS tv_show CASCADE;          
                DROP TABLE IF EXISTS character CASCADE;          
                DROP TABLE IF EXISTS actor CASCADE;          
            ";
            cmd.ExecuteNonQuery();
            Console.WriteLine("Dropped existing tables (if any).");

            cmd.CommandText = @"
                CREATE TABLE tv_show (
                    t_id INTEGER PRIMARY KEY,
                    t_name VARCHAR(200),
                    t_year INTEGER
                );

                CREATE TABLE episode (
                    e_id INTEGER PRIMARY KEY,
                    e_name VARCHAR(200),
                    e_season INTEGER,
                    e_number INTEGER,
                    e_tv_show INTEGER,
                    CONSTRAINT fk_tv_show
                        FOREIGN KEY(e_tv_show) 
                        REFERENCES tv_show(t_id)
                );

                CREATE TABLE actor (
                    a_id INTEGER PRIMARY KEY,
                    a_name VARCHAR(200)
                );
   
                CREATE TABLE character (
                    c_id INTEGER PRIMARY KEY,
                    c_name VARCHAR(200),
                    c_actor INTEGER,
                    CONSTRAINT fk_actor
                        FOREIGN KEY(c_actor) 
                        REFERENCES actor(a_id)
                );

                CREATE TABLE m2m_episode_character (
                    mec_e_id INTEGER NOT NULL,
                    mec_c_id INTEGER NOT NULL,
	                CONSTRAINT pk_m2m 
		                PRIMARY KEY(mec_e_id, mec_c_id),
                    CONSTRAINT fk_episode
                        FOREIGN KEY(mec_e_id) 
                        REFERENCES episode(e_id),
                    CONSTRAINT fk_character
                        FOREIGN KEY(mec_c_id) 
                        REFERENCES character(c_id),
	                CONSTRAINT unique_m2m
		                UNIQUE(mec_e_id, mec_c_id)
                );
            ";
            cmd.ExecuteNonQuery();
            Console.WriteLine("Created new tables.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"PostgreSQL initialization error: {ex.Message}");
        }
    }

    public void StartListening()
    {
        try
        {
            while (_isRunning)
            {
                Console.WriteLine("Waiting for connection...");
                TcpClient client = _server.AcceptTcpClient();
                Console.WriteLine("Client connected!");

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
        int moviesProcessed = 0;

        try
        {
            while (true)
            {
                string jsonData = ReceiveMessage(stream);
                if (jsonData == null) break;

                // Parse JSON message
                using JsonDocument document = JsonDocument.Parse(jsonData);
                JsonElement root = document.RootElement;

                string messageType = root.GetProperty("type").GetString();

                if (messageType == "movie_data")
                {
                    JsonElement movieData = root.GetProperty("data");
                    bool success = DenormalizeData(movieData);

                    string response = success ?
                        $"ACK: Movie denormalized successfully ({++moviesProcessed} total)" :
                        "ERROR: Failed to denormalize movie";

                    SendMessage(stream, response);
                }
                else if (messageType == "transfer_complete")
                {
                    int totalCount = root.GetProperty("count").GetInt32();
                    SendMessage(stream, $"SUCCESS: Received {totalCount} movies. Transfer complete!");
                    DataNormalizer _normalizer = new DataNormalizer();
                    _normalizer.NormalizeData(_denormalizedData);
                    PutInPostgres(_normalizer);
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Client handling error: {ex.Message}");
            SendMessage(stream, $"ERROR: {ex.Message}");
        }
        finally
        {
            client.Close();
            Console.WriteLine($"Client disconnected. Processed {moviesProcessed} movies.");
        }
    }

    private bool DenormalizeData(JsonElement movieData)
    {
        try
        {
            _denormalizedData.Add(new DenormalizedTvShow
            {
                TvShowName = movieData.TryGetProperty("t_name", out var tn) ? tn.GetString() : "Unknown",
                TvShowYear = movieData.TryGetProperty("t_year", out var ty) ? ty.GetInt32() : 0,
                EpisodeName = movieData.TryGetProperty("e_name", out var en) ? en.GetString() : "Unknown",
                EpisodeSeason = movieData.TryGetProperty("e_season", out var es) ? es.GetInt32() : 0,
                EpisodeNumber = movieData.TryGetProperty("e_number", out var enumber) ? enumber.GetInt32() : 0,
                CharacterName = movieData.TryGetProperty("c_name", out var cn) ? cn.GetString() : "Unknown",
                ActorName = movieData.TryGetProperty("a_name", out var an) ? an.GetString() : "Unknown",
            });
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Denormalize error: {ex.Message}");
            return false;
        }
    }

    private bool PutInPostgres(DataNormalizer _normalizer)
    {
        using (var conn = new NpgsqlConnection(_connectionString))
        {
            conn.Open();

            using (var transaction = conn.BeginTransaction())
        {
            try
            {
                foreach (var tvShow in _normalizer.TvShows)
                {
                    var cmd = new NpgsqlCommand("INSERT INTO tv_show (t_id, t_name, t_year) VALUES (@t_id, @t_name, @t_year)", conn);
                    cmd.Parameters.AddWithValue("t_id", tvShow.Id);
                    cmd.Parameters.AddWithValue("t_name", tvShow.Name);
                    cmd.Parameters.AddWithValue("t_year", tvShow.Year);
                    cmd.ExecuteNonQuery();
                }

                foreach (var episode in _normalizer.Episodes)
                {
                    var cmd = new NpgsqlCommand("INSERT INTO episode (e_id, e_name, e_season, e_number, e_tv_show) VALUES (@e_id, @e_name, @e_season, @e_number, @e_tv_show)", conn);
                    cmd.Parameters.AddWithValue("e_id", episode.Id);
                    cmd.Parameters.AddWithValue("e_name", episode.Name);
                    cmd.Parameters.AddWithValue("e_season", episode.Season);
                    cmd.Parameters.AddWithValue("e_number", episode.Number);
                    cmd.Parameters.AddWithValue("e_tv_show", episode.TvShowId);
                    cmd.ExecuteNonQuery();
                }

                foreach (var actor in _normalizer.Actors)
                {
                    var cmd = new NpgsqlCommand("INSERT INTO actor (a_id, a_name) VALUES (@a_id, @a_name)", conn);
                    cmd.Parameters.AddWithValue("a_id", actor.Id);
                    cmd.Parameters.AddWithValue("a_name", actor.Name);
                    cmd.ExecuteNonQuery();
                }

                foreach (var character in _normalizer.Characters)
                {
                    var cmd = new NpgsqlCommand("INSERT INTO character (c_id, c_name, c_actor) VALUES (@c_id, @c_name, @c_actor)", conn);
                    cmd.Parameters.AddWithValue("c_id", character.Id);
                    cmd.Parameters.AddWithValue("c_name", character.Name);
                    cmd.Parameters.AddWithValue("c_actor", character.ActorId);
                    cmd.ExecuteNonQuery();
                }

                foreach (var m2mEpisodeCharacter in _normalizer.M2MEpisodeCharacters)
                {
                    var cmd = new NpgsqlCommand("INSERT INTO m2m_episode_character (mec_e_id, mec_c_id) VALUES (@mec_e_id, @mec_c_id)", conn);
                    cmd.Parameters.AddWithValue("mec_e_id", m2mEpisodeCharacter.EpisodeId);
                    cmd.Parameters.AddWithValue("mec_c_id", m2mEpisodeCharacter.CharacterId);
                    cmd.ExecuteNonQuery();
                }

                transaction.Commit();
                Console.WriteLine("All data inserted successfully.");
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"An error occurred: {ex.Message}");
                Console.WriteLine("Rolling back transaction...");
                transaction.Rollback();
                return false;
            }
        }


        }
    }

    // ... (Keep the same ReceiveMessage and SendMessage methods from previous example)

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
        // PostgreSQL connection string - UPDATE THIS!
        string connectionString = "Host=localhost;Username=postgres;Password=1234;Database=tv_shows";

        MovieDBServer server = new MovieDBServer(8888, connectionString);
        server.StartListening();
    }
}