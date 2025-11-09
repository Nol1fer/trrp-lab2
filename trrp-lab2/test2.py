import sqlite3
import socket
import struct
import json
from typing import List, Dict, Any

def send_message(socket, data):
    """Send JSON data with length prefix"""
    if isinstance(data, dict):
        message = json.dumps(data).encode('utf-8')
    else:
        message = str(data).encode('utf-8')
    
    length_prefix = struct.pack('>I', len(message))
    socket.send(length_prefix + message)

def receive_message(socket):
    """Receive message with length prefix"""
    length_bytes = socket.recv(4)
    if not length_bytes:
        return None
    message_length = struct.unpack('>I', length_bytes)[0]
    
    chunks = []
    bytes_received = 0
    while bytes_received < message_length:
        chunk = socket.recv(min(message_length - bytes_received, 4096))
        if not chunk:
            raise ConnectionError("Connection lost")
        chunks.append(chunk)
        bytes_received += len(chunk)
    
    return b''.join(chunks).decode('utf-8')

def get_movies_from_sqlite(db_path: str) -> List[Dict[str, Any]]:
    """Extract movies from SQLite database"""
    conn = sqlite3.connect(db_path)
    conn.row_factory = sqlite3.Row  # This allows us to access columns by name
    cursor = conn.cursor()
    
    # First, let's see what tables we have
    cursor.execute("SELECT name FROM sqlite_master WHERE type='table';")
    tables = cursor.fetchall()
    print(f"Tables in database: {[table[0] for table in tables]}")
    
    # Assuming we have a 'movies' table - we'll adjust this based on your actual schema
    try:
        cursor.execute("SELECT * FROM movies LIMIT 5")  # First, let's see the structure
        sample_rows = cursor.fetchall()
        
        if sample_rows:
            print("Sample data structure:")
            for row in sample_rows:
                print(dict(row))
        
        # Get all movies
        cursor.execute("SELECT * FROM movies")
        movies = [dict(row) for row in cursor.fetchall()]
        
        conn.close()
        return movies
        
    except sqlite3.Error as e:
        print(f"Database error: {e}")
        # Let's try to discover the structure
        cursor.execute("SELECT * FROM sqlite_master WHERE type='table' AND name='movies'")
        table_info = cursor.fetchone()
        if table_info:
            print(f"Movies table SQL: {table_info[4]}")
        conn.close()
        return []

def send_movies_to_server(server_ip: str, server_port: int, db_path: str):
    """Main function to send movies to C# server"""
    try:
        # Connect to SQLite and get movies
        print("Reading movies from SQLite database...")
        movies = get_movies_from_sqlite(db_path)
        
        if not movies:
            print("No movies found in database!")
            return
        
        print(f"Found {len(movies)} movies in database")
        
        # Connect to C# server
        print(f"Connecting to server {server_ip}:{server_port}")
        client_socket = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        client_socket.settimeout(30.0)
        client_socket.connect((server_ip, server_port))
        print("Connected to server!")
        
        # Send movies one by one
        for i, movie in enumerate(movies, 1):
            print(f"Sending movie {i}/{len(movies)}: {movie.get('title', 'Unknown')}")
            
            # Send movie data as JSON
            send_message(client_socket, {
                "type": "movie_data",
                "data": movie
            })
            
            # Wait for acknowledgment
            response = receive_message(client_socket)
            print(f"Server response: {response}")
        
        # Send completion message
        send_message(client_socket, {"type": "transfer_complete", "count": len(movies)})
        final_response = receive_message(client_socket)
        print(f"Final response: {final_response}")
        
        client_socket.close()
        print("All movies sent successfully!")
        
    except Exception as e:
        print(f"Error: {e}")

if __name__ == "__main__":
    # Update these values for your setup
    SERVER_IP = "192.168.1.100"  # Your Windows IP
    SERVER_PORT = 8888
    DB_PATH = "movies.db"  # Path to your SQLite database on Android
    
    send_movies_to_server(SERVER_IP, SERVER_PORT, DB_PATH)