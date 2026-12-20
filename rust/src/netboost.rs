use std::io::{Read, Write};
use std::net::{TcpListener, TcpStream, ToSocketAddrs};
use std::sync::atomic::{AtomicBool, AtomicU64, Ordering};
use std::sync::Arc;
use std::thread;
use std::time::{Duration, Instant};

/// Zero-GC native Rust TCP_NODELAY proxy tunnel to stabilize Minecraft server ping.
pub struct NetBoostTunnel {
    pub local_port: u16,
    pub target_host: String,
    pub target_port: u16,
    running: Arc<AtomicBool>,
    pub bytes_proxied: Arc<AtomicU64>,
    pub connections: Arc<AtomicU64>,
}

impl NetBoostTunnel {
    pub fn start(host: &str, port: u16) -> Result<Self, String> {
        let listener = TcpListener::bind("127.0.0.1:0")
            .map_err(|e| format!("NetBoost yerel port açılamadı: {}", e))?;
        let local_port = listener
            .local_addr()
            .map_err(|e| format!("Yerel adres alınamadı: {}", e))?
            .port();
        listener
            .set_nonblocking(true)
            .map_err(|e| format!("Non-blocking hatası: {}", e))?;

        let running = Arc::new(AtomicBool::new(true));
        let bytes_proxied = Arc::new(AtomicU64::new(0));
        let connections = Arc::new(AtomicU64::new(0));

        let r_flag = running.clone();
        let b_cnt = bytes_proxied.clone();
        let c_cnt = connections.clone();
        let target_addr = format!("{}:{}", host, port);

        thread::spawn(move || {
            while r_flag.load(Ordering::Relaxed) {
                match listener.accept() {
                    Ok((client, _)) => {
                        let _ = client.set_nodelay(true);
                        let _ = client.set_nonblocking(false);
                        let t_addr = target_addr.clone();
                        let b_c = b_cnt.clone();
                        let r_c = r_flag.clone();
                        c_cnt.fetch_add(1, Ordering::Relaxed);

                        thread::spawn(move || {
                            if let Ok(remote) = TcpStream::connect(&t_addr) {
                                let _ = remote.set_nodelay(true);
                                if let (Ok(mut c_read), Ok(mut c_write), Ok(mut r_read), Ok(mut r_write)) = (
                                    client.try_clone(),
                                    client.try_clone(),
                                    remote.try_clone(),
                                    remote.try_clone(),
                                ) {
                                    let b1 = b_c.clone();
                                    let rf1 = r_c.clone();
                                    let t1 = thread::spawn(move || {
                                        let mut buf = [0u8; 32768];
                                        while rf1.load(Ordering::Relaxed) {
                                            match c_read.read(&mut buf) {
                                                Ok(0) | Err(_) => break,
                                                Ok(n) => {
                                                    if r_write.write_all(&buf[..n]).is_err() {
                                                        break;
                                                    }
                                                    b1.fetch_add(n as u64, Ordering::Relaxed);
                                                }
                                            }
                                        }
                                        let _ = r_write.shutdown(std::net::Shutdown::Write);
                                    });

                                    let mut buf = [0u8; 32768];
                                    while r_c.load(Ordering::Relaxed) {
                                        match r_read.read(&mut buf) {
                                            Ok(0) | Err(_) => break,
                                            Ok(n) => {
                                                if c_write.write_all(&buf[..n]).is_err() {
                                                    break;
                                                }
                                                b_c.fetch_add(n as u64, Ordering::Relaxed);
                                            }
                                        }
                                    }
                                    let _ = c_write.shutdown(std::net::Shutdown::Write);
                                    let _ = t1.join();
                                }
                            }
                        });
                    }
                    Err(ref e) if e.kind() == std::io::ErrorKind::WouldBlock => {
                        thread::sleep(Duration::from_millis(20));
                    }
                    Err(_) => break,
                }
            }
        });

        Ok(Self {
            local_port,
            target_host: host.to_string(),
            target_port: port,
            running,
            bytes_proxied,
            connections,
        })
    }

    pub fn stop(&self) {
        self.running.store(false, Ordering::Relaxed);
    }
}

impl Drop for NetBoostTunnel {
    fn drop(&mut self) {
        self.stop();
    }
}

/// Measure real TCP handshake latency to a Minecraft server in milliseconds.
pub fn ping_server_tcp(address: &str) -> Option<u128> {
    let addr_str = if address.contains(':') {
        address.to_string()
    } else {
        format!("{}:25565", address)
    };
    let sock_addr = addr_str.to_socket_addrs().ok()?.next()?;
    let start = Instant::now();
    let stream = TcpStream::connect_timeout(&sock_addr, Duration::from_millis(2200)).ok()?;
    let _ = stream.set_nodelay(true);
    let ms = start.elapsed().as_millis();
    drop(stream);
    Some(ms)
}
