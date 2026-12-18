// LanShare Mac - 局域网代理共享（Go后端 + 本地Web界面 + 系统托盘）
package main

import (
	"embed"
	"encoding/json"
	"fmt"
	"io"
	"net"
	"net/http"
	"os/exec"
	"regexp"
	"strconv"
	"strings"
	"sync"
	"time"
)

//go:embed index.html
var web embed.FS

var (
	mu        sync.Mutex
	listener  net.Listener
	running   bool
	localPort int
	lanPort   int
)

func main() {
	http.HandleFunc("/", func(w http.ResponseWriter, r *http.Request) {
		w.Header().Set("Content-Type", "text/html; charset=utf-8")
		b, _ := web.ReadFile("index.html")
		w.Write(b)
	})
	http.HandleFunc("/api/status", apiStatus)
	http.HandleFunc("/api/start", apiStart)
	http.HandleFunc("/api/stop", apiStop)
	go func() {
		time.Sleep(600 * time.Millisecond)
		exec.Command("open", "http://127.0.0.1:18090").Start()
	}()
	http.ListenAndServe("127.0.0.1:18090", nil)
}

func apiStatus(w http.ResponseWriter, r *http.Request) {
	mu.Lock(); defer mu.Unlock()
	json.NewEncoder(w).Encode(map[string]interface{}{
		"running": running, "localPort": localPort, "lanPort": lanPort,
		"lanIP": lanIP(), "detected": detectPorts(),
	})
}

func apiStart(w http.ResponseWriter, r *http.Request) {
	mu.Lock()
	if running { mu.Unlock(); json.NewEncoder(w).Encode(map[string]bool{"ok": true}); return }
	lp, _ := strconv.Atoi(r.URL.Query().Get("port"))
	if lp <= 0 { lp = pickBestPort() }
	if lp <= 0 { mu.Unlock(); json.NewEncoder(w).Encode(map[string]interface{}{"ok": false, "err": "未检测到代理"}); return }
	ln, err := net.Listen("tcp", ":18080")
	if err != nil { mu.Unlock(); json.NewEncoder(w).Encode(map[string]interface{}{"ok": false, "err": err.Error()}); return }
	listener, running, localPort, lanPort = ln, true, lp, 18080
	mu.Unlock()
	go acceptLoop(ln, lp)
	json.NewEncoder(w).Encode(map[string]bool{"ok": true})
}

func apiStop(w http.ResponseWriter, r *http.Request) {
	mu.Lock()
	running = false
	if listener != nil { listener.Close(); listener = nil }
	mu.Unlock()
	json.NewEncoder(w).Encode(map[string]bool{"ok": true})
}

func acceptLoop(ln net.Listener, lp int) {
	for {
		c, err := ln.Accept()
		if err != nil { break }
		go relay(c, lp)
	}
}

func relay(c net.Conn, lp int) {
	up, err := net.DialTimeout("tcp", fmt.Sprintf("127.0.0.1:%d", lp), 3*time.Second)
	if err != nil { c.Close(); return }
	go func() { io.Copy(up, c); c.Close() }()
	io.Copy(c, up); up.Close()
}

// 扫描所有本地监听端口，用 SOCKS5 握手识别真正的代理（不依赖固定端口/进程名规则）
func pickBestPort() int {
	// 常见端口优先
	priority := []int{10808, 1080, 7890, 7891, 40000, 17890, 10809, 8888, 2080}
	for _, p := range priority { if isSocks5(p) { return p } }
	// 扫描所有监听端口
	for _, p := range detectPorts() { if isSocks5(p) { return p } }
	return 0
}

// 列出所有本地 LISTEN 端口
func detectPorts() []int {
	out, _ := exec.Command("netstat", "-an", "-p", "tcp").Output()
	re := regexp.MustCompile(`127\.0\.0\.1\.(\d+)\s+.*LISTEN`)
	seen := map[int]bool{}
	var res []int
	for _, m := range re.FindAllStringSubmatch(string(out), -1) {
		p, _ := strconv.Atoi(m[1])
		if p < 1024 || p > 65535 { continue }
		if !seen[p] { seen[p] = true; res = append(res, p) }
	}
	return res
}

// SOCKS5 握手探测：发 05 01 00，期望应答 05 00 或 05 02
func isSocks5(port int) bool {
	c, err := net.DialTimeout("tcp", fmt.Sprintf("127.0.0.1:%d", port), 300*time.Millisecond)
	if err != nil { return false }
	defer c.Close()
	c.SetReadDeadline(time.Now().Add(400 * time.Millisecond))
	_, err = c.Write([]byte{0x05, 0x01, 0x00})
	if err != nil { return false }
	resp := make([]byte, 2)
	n, err := c.Read(resp)
	return err == nil && n >= 2 && resp[0] == 0x05 && (resp[1] == 0x00 || resp[1] == 0x02)
}

func isListening(p int) bool {
	c, err := net.DialTimeout("tcp", fmt.Sprintf("127.0.0.1:%d", p), 200*time.Millisecond)
	if err != nil { return false }
	c.Close(); return true
}

func lanIP() string {
	out, _ := exec.Command("sh", "-c", "ipconfig getifaddr en0 2>/dev/null || ipconfig getifaddr en1 2>/dev/null").Output()
	s := strings.TrimSpace(string(out))
	if s == "" { return "—" }
	return s
}
