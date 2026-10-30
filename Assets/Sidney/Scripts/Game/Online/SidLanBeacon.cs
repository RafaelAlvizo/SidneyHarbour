using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Same-network towns find each other on their own, so nobody types or shares an IP address: a LAN host
    /// announces its town once a second (a UDP broadcast on <see cref="Port"/> to every network it is on), and the Play
    /// together window listens and lists the towns it hears.  An announcement carries the protocol (only towns this
    /// build can join are listed), the Netcode port, the town's name and how full it is; the address is simply where the
    /// announcement came from.  A host listening on 127.0.0.1 only (local tests) announces on this PC only.</summary>
    public static class SidLanBeacon
    {
        public const ushort Port = SidOnline.DefaultPort + 1;
        const string Tag = "SidneyTown";

        /// <summary>A same-network town heard in the last few seconds.</summary>
        public struct Town { public string id, name; public int players, capacity; public IPEndPoint address; public float heard; }

        static UdpClient listener, sender;
        static volatile bool listening;
        static readonly ConcurrentQueue<(IPAddress from, string text)> inbox = new ConcurrentQueue<(IPAddress, string)>();
        static readonly Dictionary<string, Town> heard = new Dictionary<string, Town>();
        static readonly string townId = Guid.NewGuid().ToString("N").Substring(0, 12);
        static float nextAnnounce, targetsAt = -100;
        static List<IPEndPoint> targets;

        // ------------------------------------------------------------ host side
        /// <summary>Host of a same-network town: call every frame; it sends at most once a second.</summary>
        public static void Announce(string name, int players, int capacity, ushort gamePort, string listenAddress)
        {
            if (Time.unscaledTime < nextAnnounce) return;
            nextAnnounce = Time.unscaledTime + 1;
            try
            {
                if (sender == null) sender = new UdpClient(new IPEndPoint(IPAddress.Any, 0)) { EnableBroadcast = true };
                var data = Encoding.UTF8.GetBytes(string.Join("|", Tag, SidOnline.Protocol, townId, gamePort, players, capacity, name ?? ""));
                bool localOnly = IPAddress.TryParse(listenAddress ?? "", out var listen) && IPAddress.IsLoopback(listen);
                foreach (var to in localOnly ? new List<IPEndPoint> { new IPEndPoint(IPAddress.Loopback, Port) } : Targets())
                    try { sender.Send(data, data.Length, to); } catch (Exception) { }    // one network refusing a broadcast doesn't stop the others
            }
            catch (Exception e) { SidOnline.Log("lan announce: " + e.Message); nextAnnounce = Time.unscaledTime + 10; }
        }

        /// <summary>The town closed (or this game left it): stop announcing.</summary>
        public static void StopAnnouncing()
        {
            try { sender?.Close(); } catch { }
            sender = null;
        }

        /// <summary>The broadcast address of every network this PC is on (Windows sends 255.255.255.255 out of one card
        /// only), plus 127.0.0.1 so copies on this same PC hear it too.  Looked up again every 10 s.</summary>
        static List<IPEndPoint> Targets()
        {
            if (targets != null && Time.unscaledTime - targetsAt < 10) return targets;
            targetsAt = Time.unscaledTime;
            var list = new List<IPAddress> { IPAddress.Broadcast, IPAddress.Loopback };
            try
            {
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var u in n.GetIPProperties().UnicastAddresses)
                    {
                        try
                        {
                            if (u.Address.AddressFamily != AddressFamily.InterNetwork || u.IPv4Mask == null) continue;
                            byte[] a = u.Address.GetAddressBytes(), m = u.IPv4Mask.GetAddressBytes(), b = new byte[4];
                            if (m.All(x => x == 0)) continue;
                            for (int i = 0; i < 4; i++) b[i] = (byte)(a[i] | ~m[i]);
                            list.Add(new IPAddress(b));
                        }
                        catch (Exception) { }                  // a card without a mask: the general broadcast covers it
                    }
                }
            }
            catch (Exception e) { SidOnline.Log("lan networks: " + e.Message); }
            return targets = list.Distinct().Select(a => new IPEndPoint(a, Port)).ToList();
        }

        // ------------------------------------------------------------ looking for towns
        /// <summary>Start hearing announcements (the Play together window while it is open).  Several copies on one PC
        /// can all listen at once.</summary>
        public static void Listen()
        {
            if (listening) return;
            try
            {
                var sock = new UdpClient();
                sock.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                sock.Client.Bind(new IPEndPoint(IPAddress.Any, Port));
                listener = sock; listening = true;
                new Thread(() =>
                {
                    var any = new IPEndPoint(IPAddress.Any, 0);
                    while (listening)
                    {
                        try { var d = sock.Receive(ref any); inbox.Enqueue((any.Address, Encoding.UTF8.GetString(d))); }
                        catch (Exception) { if (!listening) break; }
                    }
                }) { IsBackground = true, Name = "Sidney LAN towns" }.Start();
            }
            catch (Exception e) { SidOnline.Log("lan listen: " + e.Message); }
        }

        public static void StopListening()
        {
            if (!listening) return;
            listening = false;
            try { listener?.Close(); } catch { }
            listener = null;
            heard.Clear();
            while (inbox.TryDequeue(out _)) { }
        }

        /// <summary>Same-network towns heard in the last 4 s, busiest first (this game's own town left out).</summary>
        public static List<Town> Towns
        {
            get
            {
                while (inbox.TryDequeue(out var m)) Read(m.from, m.text);
                float now = Time.unscaledTime;
                return heard.Values.Where(t => now - t.heard < 4).OrderByDescending(t => t.players).ThenBy(t => t.name, StringComparer.OrdinalIgnoreCase).ToList();
            }
        }

        static void Read(IPAddress from, string text)
        {
            var p = text.Split(new[] { '|' }, 7);
            if (p.Length < 7 || p[0] != Tag || p[1] != SidOnline.Protocol || p[2] == townId) return;
            if (!ushort.TryParse(p[3], out var port) || !int.TryParse(p[4], out var players) || !int.TryParse(p[5], out var capacity)) return;
            // a town on this PC is heard twice (127.0.0.1 and its network address): keep the one heard first
            var address = new IPEndPoint(heard.TryGetValue(p[2], out var known) ? known.address.Address : from, port);
            heard[p[2]] = new Town { id = p[2], name = p[6].Length > 0 ? p[6] : "A Sidney", players = players, capacity = capacity, address = address, heard = Time.unscaledTime };
        }
    }
}
