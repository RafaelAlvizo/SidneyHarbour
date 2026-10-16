using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using System.Collections.Concurrent;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Lightweight co-op over UDP: LAN discovery, host-relayed avatar sync (position,
    /// animation, look), text chat and push-to-talk voice (16 kHz mu-law, spatialised at the
    /// speaker's avatar).  The host's clock and weather are authoritative.
    /// Internet play works by joining the host's public IP with UDP port 47115 forwarded.</summary>
    public class SidNet : MonoBehaviour
    {
        public static SidNet I;
        public const int GamePort = 47115, BeaconPort = 47116;
        enum Msg : byte { Hello = 1, Welcome = 2, State = 3, Chat = 4, Voice = 5, Bye = 6, Beacon = 7, Clock = 8 }
        public bool IsHost, Connected;
        UdpClient sock, beaconSock; Thread rx, beaconRx; volatile bool alive;
        readonly ConcurrentQueue<(IPEndPoint from, byte[] data)> inbox = new ConcurrentQueue<(IPEndPoint, byte[])>();
        readonly Dictionary<byte, Peer> peers = new Dictionary<byte, Peer>();
        readonly Dictionary<string, (IPEndPoint ep, string name, float seen, int players)> found = new Dictionary<string, (IPEndPoint, string, float, int)>();
        IPEndPoint hostEP; byte myId; byte nextId = 2; float sendTimer, beaconTimer, clockTimer;
        public GameObject avatarPrefab;
        public GameObject[] heroPrefabs;
        // voice
        AudioClip mic; int micPos; bool talking; ushort voiceSeq;
        static readonly List<string> chatLog = new List<string>();

        class Peer
        {
            public byte id; public string name; public IPEndPoint ep; public float lastSeen;
            public GameObject avatar; public SidCharacter body; public Vector3 pos; public float yaw, speed; public byte flags;
            public AudioSource voice; public float[] ring = new float[16000 * 2]; public int writePos, readPos;
            public SidLook look = new SidLook();
        }

        static void Ensure() { if (!I) { I = new GameObject("Sidney Net").AddComponent<SidNet>(); DontDestroyOnLoad(I.gameObject); } }

        // ------------------------------------------------------------ lobby UI
        public static void ShowLobby()
        {
            Ensure();
            I.StartBeaconListener();
            GameObject root = null;
            var body = SidUI.Modal("Visit a friend", out root, 1000, 760, "Play together on the same network — or over the internet with your host's IP address", () => { Destroy(root); });
            var col = SidUI.VStack(body, 16); col.Fill();
            SidUI.Label(col, "<b>Host</b> — open your town so a friend can walk in. Start or continue your game, then press <b>Open my town</b> in the pause menu… or right here:", 24, SidUI.Body, SidUI.InkSoft).rectTransform.Size(0, 70);
            SidUI.Button(col, "Open my town and start playing", () => { Destroy(root); I.Host(); if (SidSave.HasSave) SidGame.I.Continue(); else SidGame.I.NewGame(SidSave.Settings.playerName, new SidLook()); }, SidUI.Style.Primary, 26, 0, 68);
            SidUI.Label(col, "<b>Join</b> — towns open on your network:", 24, SidUI.Body, SidUI.InkSoft).rectTransform.Size(0, 40);
            var list = SidUI.VStack(col, 10); list.Size(0, 230);
            var ipRow = SidUI.HStack(col, 12); ipRow.Size(0, 66);
            var field = SidUI.Panel(ipRow, Color.white, SidUI.Round, "IP"); ((RectTransform)field.transform).Size(420, 60);
            var input = field.gameObject.AddComponent<InputField>();
            var it = SidUI.Label(field.transform, "", 26, SidUI.Bold, SidUI.Ink); ((RectTransform)it.transform).Fill(14);
            var ph = SidUI.Label(field.transform, "Host IP address", 26, SidUI.Body, new Color(0.6f, 0.55f, 0.5f)); ((RectTransform)ph.transform).Fill(14);
            input.textComponent = it; input.placeholder = ph;
            SidUI.Button(ipRow, "Join", () => { if (IPAddress.TryParse(input.text.Trim(), out var ip)) { Destroy(root); I.Join(new IPEndPoint(ip, GamePort)); } }, SidUI.Style.Primary, 26, 180, 60);
            I.StartCoroutine(I.RefreshList(list, root));
        }

        System.Collections.IEnumerator RefreshList(RectTransform list, GameObject root)
        {
            while (root)
            {
                SidUI.Clear(list);
                var now = Time.unscaledTime;
                var hosts = found.Values.Where(h => now - h.seen < 4).ToList();
                if (hosts.Count == 0) SidUI.Label(list, "Looking for towns nearby…", 22, SidUI.Body, SidUI.InkSoft).rectTransform.Size(0, 40);
                foreach (var h in hosts)
                {
                    var ep = h.ep;
                    SidUI.Button(list, h.name + "'s Sidney · " + h.players + " here · " + ep.Address, () => { Destroy(root); Join(ep); }, SidUI.Style.Secondary, 24, 0, 60);
                }
                yield return new WaitForSecondsRealtime(1f);
            }
        }

        // ------------------------------------------------------------ sockets
        void OpenSocket(int port)
        {
            Close();
            sock = new UdpClient(port);
            sock.Client.ReceiveBufferSize = 1 << 20;
            alive = true;
            rx = new Thread(() =>
            {
                var any = new IPEndPoint(IPAddress.Any, 0);
                while (alive)
                {
                    try { var d = sock.Receive(ref any); inbox.Enqueue((new IPEndPoint(any.Address, any.Port), d)); }
                    catch (Exception) { if (!alive) break; }
                }
            }) { IsBackground = true };
            rx.Start();
        }

        void StartBeaconListener()
        {
            if (beaconSock != null) return;
            try
            {
                beaconSock = new UdpClient();
                beaconSock.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                beaconSock.Client.Bind(new IPEndPoint(IPAddress.Any, BeaconPort));
                alive = true;
                beaconRx = new Thread(() =>
                {
                    var any = new IPEndPoint(IPAddress.Any, 0);
                    while (alive)
                    {
                        try { var d = beaconSock.Receive(ref any); inbox.Enqueue((new IPEndPoint(any.Address, GamePort), d)); }
                        catch (Exception) { if (!alive) break; }
                    }
                }) { IsBackground = true };
                beaconRx.Start();
            }
            catch (Exception e) { Debug.LogWarning("beacon listen: " + e.Message); }
        }

        public void Host()
        {
            try { OpenSocket(GamePort); IsHost = true; Connected = true; myId = 1; SidHUD.I?.Toast("Your town is open to friends", SidUI.Sea); }
            catch (Exception e) { Debug.LogWarning(e); SidHUD.I?.Toast("Couldn't open the town: " + e.Message, SidUI.Coral); }
        }

        public void Join(IPEndPoint host)
        {
            try
            {
                OpenSocket(0); IsHost = false; hostEP = host;
                Send(host, Msg.Hello, w => { w.Write(SidSave.Settings.playerName); WriteLook(w, SidSave.State.look); });
                if (SidSave.HasSave) SidGame.I.Continue(); else SidGame.I.NewGame(SidSave.Settings.playerName, new SidLook());
                SidHUD.I?.Toast("Knocking on your friend's door…", SidUI.Sea);
            }
            catch (Exception e) { Debug.LogWarning(e); }
        }

        void Close()
        {
            alive = false;
            try { sock?.Close(); } catch { }
            sock = null;
        }
        void OnDestroy() { if (Connected) Broadcast(Msg.Bye, w => w.Write(myId)); Close(); try { beaconSock?.Close(); } catch { } }
        void OnApplicationQuit() { OnDestroy(); }

        void Send(IPEndPoint to, Msg type, Action<BinaryWriter> body)
        {
            if (sock == null || to == null) return;
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)type); body?.Invoke(w);
                var data = ms.ToArray();
                try { sock.Send(data, data.Length, to); } catch (Exception) { }
            }
        }
        void Broadcast(Msg type, Action<BinaryWriter> body, byte except = 0)
        {
            if (IsHost) { foreach (var p in peers.Values) if (p.id != except && p.ep != null) Send(p.ep, type, body); }
            else Send(hostEP, type, body);
        }
        void Relay(byte[] data, byte except) { if (!IsHost) return; foreach (var p in peers.Values) if (p.id != except && p.ep != null) try { sock.Send(data, data.Length, p.ep); } catch { } }

        static void WriteLook(BinaryWriter w, SidLook l)
        {
            w.Write((byte)l.hair); w.Write((byte)l.skin); w.Write((byte)l.hero);
            foreach (var c in new[] { l.hairColor, l.top, l.bottom }) { w.Write((byte)(c.r * 255)); w.Write((byte)(c.g * 255)); w.Write((byte)(c.b * 255)); }
        }
        static SidLook ReadLook(BinaryReader r)
        {
            var l = new SidLook { hair = r.ReadByte(), skin = r.ReadByte(), hero = r.ReadByte() };
            Color C() => new Color(r.ReadByte() / 255f, r.ReadByte() / 255f, r.ReadByte() / 255f);
            l.hairColor = C(); l.top = C(); l.bottom = C();
            return l;
        }

        // ------------------------------------------------------------ frame
        void Update()
        {
            while (inbox.TryDequeue(out var m)) Handle(m.from, m.data);
            if (!Connected && !IsHost) return;
            float dt = Time.unscaledDeltaTime;
            sendTimer -= dt;
            var pl = SidPlayer.I;
            if (sendTimer <= 0 && pl && sock != null)
            {
                sendTimer = 1f / 15f;
                var p = pl.transform.position; float y = pl.transform.eulerAngles.y;
                float spd = pl.body && pl.body.animator ? pl.body.animator.GetFloat("Speed") : 0;
                byte flags = (byte)((pl.IsSeated ? 1 : 0) | (SidDialogue.IsOpen ? 2 : 0) | (pl.body && pl.body.animator && pl.body.animator.GetBool("Dance") ? 4 : 0) | (pl.GroundSitting ? 8 : 0));
                Broadcast(Msg.State, w => { w.Write(myId); w.Write(p.x); w.Write(p.y); w.Write(p.z); w.Write(y); w.Write(spd); w.Write(flags); });
            }
            if (IsHost)
            {
                beaconTimer -= dt;
                if (beaconTimer <= 0)
                {
                    beaconTimer = 1f;
                    try
                    {
                        using (var ms = new MemoryStream()) using (var w = new BinaryWriter(ms))
                        {
                            w.Write((byte)Msg.Beacon); w.Write(SidSave.Settings.playerName); w.Write((byte)(peers.Count + 1));
                            var d = ms.ToArray(); sock.EnableBroadcast = true; sock.Send(d, d.Length, new IPEndPoint(IPAddress.Broadcast, BeaconPort));
                        }
                    }
                    catch { }
                }
                clockTimer -= dt;
                if (clockTimer <= 0) { clockTimer = 5; var s = SidSave.State; Broadcast(Msg.Clock, w => { w.Write(s.day); w.Write(s.minutes); w.Write((byte)s.weather); }); }
            }
            // remote avatars
            foreach (var p in peers.Values.ToList())
            {
                if (Time.unscaledTime - p.lastSeen > 8) { RemovePeer(p); continue; }
                if (!p.avatar) SpawnAvatar(p);
                if (!p.avatar) continue;
                var t = p.avatar.transform;
                t.position = Vector3.Lerp(t.position, p.pos, 1 - Mathf.Exp(-10 * dt));
                t.rotation = Quaternion.Slerp(t.rotation, Quaternion.Euler(0, p.yaw, 0), 1 - Mathf.Exp(-10 * dt));
                p.body.Move(p.speed);
                if ((p.flags & 8) != 0) p.body.SitAt(t, 0, true); else p.body.Sit((p.flags & 1) != 0);
                p.body.Talk((p.flags & 2) != 0); p.body.Dance((p.flags & 4) != 0);
            }
            Voice();
        }

        void Handle(IPEndPoint from, byte[] data)
        {
            if (data.Length < 1) return;
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                var type = (Msg)r.ReadByte();
                switch (type)
                {
                    case Msg.Beacon:
                    {
                        string name = r.ReadString(); int n = r.ReadByte();
                        found[from.Address.ToString()] = (from, name, Time.unscaledTime, n);
                        break;
                    }
                    case Msg.Hello when IsHost:
                    {
                        var p = peers.Values.FirstOrDefault(x => x.ep.Equals(from)) ?? new Peer { id = nextId++, ep = from };
                        p.name = r.ReadString(); p.look = ReadLook(r); p.lastSeen = Time.unscaledTime; peers[p.id] = p;
                        var s = SidSave.State;
                        Send(from, Msg.Welcome, w => { w.Write(p.id); w.Write(s.day); w.Write(s.minutes); w.Write((byte)s.weather); w.Write(SidSave.Settings.playerName); WriteLook(w, s.look); });
                        SidHUD.I?.Toast(p.name + " has come to visit!", SidUI.Coral, 5);
                        SidAudio.Play("bell", 0.6f);
                        break;
                    }
                    case Msg.Welcome when !IsHost:
                    {
                        myId = r.ReadByte(); var s = SidSave.State; s.day = r.ReadInt32(); s.minutes = r.ReadSingle(); s.weather = r.ReadByte();
                        var host = new Peer { id = 1, ep = hostEP, name = r.ReadString(), lastSeen = Time.unscaledTime }; host.look = ReadLook(r);
                        peers[1] = host; Connected = true;
                        SidHUD.I?.Toast("Welcome to " + host.name + "'s Sidney!", SidUI.Coral, 5);
                        break;
                    }
                    case Msg.State:
                    {
                        byte id = r.ReadByte(); if (id == myId) break;
                        if (!peers.TryGetValue(id, out var p)) { if (IsHost) break; p = new Peer { id = id, name = "Friend" }; peers[id] = p; }
                        p.pos = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); p.yaw = r.ReadSingle(); p.speed = r.ReadSingle(); p.flags = r.ReadByte();
                        p.lastSeen = Time.unscaledTime;
                        Relay(data, id);
                        break;
                    }
                    case Msg.Chat:
                    {
                        byte id = r.ReadByte(); string text = r.ReadString();
                        if (peers.TryGetValue(id, out var p)) { if (p.avatar) SidHUD.I?.Bark(p.avatar.transform, text, 6); chatLog.Add(p.name + ": " + text); SidAudio.Play("chat", 0.4f, true); }
                        Relay(data, id);
                        break;
                    }
                    case Msg.Voice:
                    {
                        byte id = r.ReadByte(); r.ReadUInt16(); int n = r.ReadUInt16(); var bytes = r.ReadBytes(n);
                        if (peers.TryGetValue(id, out var p)) for (int i = 0; i < bytes.Length; i++) { p.ring[p.writePos] = MuLawDecode(bytes[i]); p.writePos = (p.writePos + 1) % p.ring.Length; }
                        Relay(data, id);
                        break;
                    }
                    case Msg.Clock when !IsHost:
                    {
                        var s = SidSave.State; s.day = r.ReadInt32(); float m = r.ReadSingle(); if (Mathf.Abs(m - s.minutes) > 2) s.minutes = m; s.weather = r.ReadByte();
                        break;
                    }
                    case Msg.Bye:
                    {
                        byte id = r.ReadByte(); if (peers.TryGetValue(id, out var p)) RemovePeer(p);
                        Relay(data, id);
                        break;
                    }
                }
            }
        }

        void SpawnAvatar(Peer p)
        {
            var prefab = heroPrefabs != null && heroPrefabs.Length > 0 ? heroPrefabs[SidLooks.HeroIndex(p.look) % heroPrefabs.Length] : null;
            if (!prefab) prefab = avatarPrefab ? avatarPrefab : (SidGame.I ? SidGame.I.player.body.gameObject : null);
            if (!prefab || !SidPlayer.I) return;
            p.avatar = Instantiate(prefab, p.pos, Quaternion.Euler(0, p.yaw, 0));
            p.avatar.name = "Friend " + p.name;
            foreach (var c in p.avatar.GetComponentsInChildren<MonoBehaviour>()) if (!(c is SidCharacter)) Destroy(c);
            p.body = p.avatar.GetComponent<SidCharacter>() ?? p.avatar.GetComponentInChildren<SidCharacter>();
            SidLooks.Apply(p.body, p.look);
            p.voice = p.avatar.AddComponent<AudioSource>(); p.voice.spatialBlend = 1; p.voice.minDistance = 2; p.voice.maxDistance = 30; p.voice.loop = true;
            var peer = p;
            p.voice.clip = AudioClip.Create("voice " + p.name, 16000, 1, 16000, true, data =>
            {
                for (int i = 0; i < data.Length; i++)
                {
                    if (peer.readPos == peer.writePos) { data[i] = 0; continue; }
                    data[i] = peer.ring[peer.readPos] * SidSave.Settings.voice; peer.readPos = (peer.readPos + 1) % peer.ring.Length;
                }
            });
            p.voice.Play();
            SidHUD.I?.Bark(p.avatar.transform, p.name, 4);
        }

        void RemovePeer(Peer p)
        {
            if (p.avatar) Destroy(p.avatar);
            peers.Remove(p.id);
            SidHUD.I?.Toast(p.name + " has gone home", SidUI.Sea);
        }

        // ------------------------------------------------------------ chat & voice
        public static void OpenChat()
        {
            if (!I || !I.Connected) { SidHUD.I?.Toast("Chat works when a friend is visiting (Co-op from the title screen)", SidUI.Sea); return; }
            GameObject root = null;
            var body = SidUI.Modal("Chat", out root, 900, 560, null, () => { Destroy(root); SidGame.I.SetMode(SidGame.GameMode.Play); });
            SidGame.I.SetMode(SidGame.GameMode.Window);
            var log = SidUI.Label(body, string.Join("\n", chatLog.Skip(Mathf.Max(0, chatLog.Count - 8))), 24, SidUI.Body, SidUI.InkSoft, TextAnchor.LowerLeft);
            ((RectTransform)log.transform).Place(Vector2.zero, Vector2.one, new Vector2(0, 90), Vector2.zero);
            var field = SidUI.Panel(body, Color.white, SidUI.Round, "Input"); ((RectTransform)field.transform).Place(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 64));
            var input = field.gameObject.AddComponent<InputField>();
            var it = SidUI.Label(field.transform, "", 26, SidUI.Bold, SidUI.Ink); ((RectTransform)it.transform).Fill(14);
            input.textComponent = it; input.characterLimit = 140;
            input.onEndEdit.AddListener(txt =>
            {
                if (string.IsNullOrWhiteSpace(txt)) return;
                I.Broadcast(Msg.Chat, w => { w.Write(I.myId); w.Write(txt); });
                chatLog.Add(SidSave.Settings.playerName + ": " + txt);
                SidHUD.I?.Bark(SidPlayer.I.transform, txt, 6);
                Destroy(root); SidGame.I.SetMode(SidGame.GameMode.Play);
            });
            input.ActivateInputField();
        }

        void Voice()
        {
            bool want = Connected && Input.GetKey(KeyCode.V) && SidGame.I && SidGame.I.Mode == SidGame.GameMode.Play && Microphone.devices.Length > 0;
            if (want && !talking) { mic = Microphone.Start(null, true, 1, 16000); micPos = 0; talking = true; }
            else if (!want && talking) { Microphone.End(null); talking = false; }
            if (!talking || !mic) return;
            int pos = Microphone.GetPosition(null);
            int avail = (pos - micPos + mic.samples) % mic.samples;
            while (avail >= 320)
            {
                var buf = new float[320]; mic.GetData(buf, micPos);
                var enc = new byte[320]; for (int i = 0; i < 320; i++) enc[i] = MuLawEncode(buf[i]);
                var seq = voiceSeq++;
                Broadcast(Msg.Voice, w => { w.Write(myId); w.Write(seq); w.Write((ushort)enc.Length); w.Write(enc); });
                micPos = (micPos + 320) % mic.samples; avail -= 320;
            }
        }

        static byte MuLawEncode(float f)
        {
            int s = (int)(Mathf.Clamp(f, -1, 1) * 32635); int sign = (s >> 8) & 0x80; if (sign != 0) s = -s; s += 132;
            int exp = 7; for (int mask = 0x4000; (s & mask) == 0 && exp > 0; exp--, mask >>= 1) { }
            int man = (s >> (exp + 3)) & 0x0F;
            return (byte)~(sign | (exp << 4) | man);
        }
        static float MuLawDecode(byte b)
        {
            int u = ~b; int sign = u & 0x80, exp = (u >> 4) & 7, man = u & 0x0F;
            int s = ((man << 3) + 132) << exp; s -= 132;
            return (sign != 0 ? -s : s) / 32768f;
        }
    }
}
