import socket
import time

def basic_client_test():
    try:
        # Replace with your Windows laptop's IP address
        server_ip = "192.168.8.73"  # You'll need to change this!
        server_port = 8888
        
        print(f"Connecting to {server_ip}:{server_port}")
        
        # Create socket
        client_socket = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        client_socket.connect((server_ip, server_port))
        print("Connected to server!")
        
        # Send test messages
        test_messages = [
            "A" * 2000,  # 2000 'A' characters
            "B" * 500,   # 500 'B' characters  
            "Normal message"
        ]
        
        for message in test_messages:
            print(f"Sending: {message}")
            client_socket.send(message.encode('utf-8'))
            
            # Wait for response
            response = client_socket.recv(1024).decode('utf-8')
            print(f"Received: {response}")
            
            time.sleep(1)  # Small delay between messages
        
        client_socket.close()
        print("Connection closed")
        
    except Exception as e:
        print(f"Client error: {e}")

if __name__ == "__main__":
    basic_client_test()