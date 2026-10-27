"""Loopback-only UDP delay/jitter proxy for the multiplayer contact acceptance test."""
import argparse
import heapq
import random
import selectors
import socket
import time

p = argparse.ArgumentParser()
p.add_argument("--host-port", type=int, default=7810)
p.add_argument("--ports", type=int, nargs="+", default=[7811, 7812])
p.add_argument("--delay-ms", type=float, default=100)
p.add_argument("--jitter-ms", type=float, default=15)
a = p.parse_args()
rng = random.Random(27010)
selector = selectors.DefaultSelector()
pending = []
counter = 0
for port in a.ports:
    front = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    back = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    front.bind(("127.0.0.1", port))
    back.bind(("127.0.0.1", 0))
    pair = {"front": front, "back": back, "client": None}
    for sock, side in ((front, "front"), (back, "back")):
        sock.setblocking(False)
        selector.register(sock, selectors.EVENT_READ, (pair, side))
while True:
    now = time.monotonic()
    while pending and pending[0][0] <= now:
        _, _, sock, packet, target = heapq.heappop(pending)
        try:
            sock.sendto(packet, target)
        except OSError:
            pass
    timeout = min(0.01, max(0, pending[0][0] - now)) if pending else 0.01
    for key, _ in selector.select(timeout):
        pair, side = key.data
        try:
            packet, source = key.fileobj.recvfrom(65535)
        except OSError:
            continue
        if source[0] != "127.0.0.1":
            continue
        if side == "front":
            pair["client"] = source
            sock, target = pair["back"], ("127.0.0.1", a.host_port)
        else:
            if source != ("127.0.0.1", a.host_port) or pair["client"] is None:
                continue
            sock, target = pair["front"], pair["client"]
        counter += 1
        delay = max(0, a.delay_ms + rng.uniform(-a.jitter_ms, a.jitter_ms)) / 1000
        heapq.heappush(pending, (time.monotonic() + delay, counter, sock, packet, target))
