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
    /// speaker's avatar).  The host's clock and weather are authoritative.  Towns are found by LAN discovery (the
    /// host's beacon), so nobody types an IP; internet play goes through the Play window's session codes (SidOnline).</summary>
    public class SidNet : MonoBehaviour
    {
        public static SidNet I;
        public const int GamePort = 47115, BeaconPort = 47116;
        enum Msg : byte { Hello = 1, Welcome = 2, State = 3, Chat = 4, Voice = 5, Bye = 6, Beacon = 7, Clock = 8,
            Look = 20, VersionMismatch = 22 }
        const string ContactProtocol = "SidneyContacts/1";
        uint contactSequence, contactAck, contactEpoch = 1, appliedEpoch;
        bool contactWarp = true;
        Vector3 contactAccepted;
        Vector3 contactTravel, contactObserved;
        bool contactObservedValid;
        readonly Dictionary<uint, Vector3> contactSent = new Dictionary<uint, Vector3>();
        readonly List<SidPlayerContacts.Body> contactPeers = new List<SidPlayerContacts.Body>(4);
        public bool IsHost, Connected;
        public ulong ContactId => myId;
        internal Vector3 ContactAcceptedPosition => IsHost || contactAck == 0 ? SidPlayer.I.transform.position : contactAccepted;
        internal void MarkContactWarp() { contactEpoch++; contactWarp = true; contactSent.Clear(); contactObservedValid = false; contactTravel = Vector3.zero; }
        internal void ContactBodies(List<SidPlayerContacts.Body> bodies, bool displayed = false)
        {
            foreach (var p in peers.Values)
                if (p.hasPosition)
                {
                    var shape = SidPlayerContacts.Shape(p.id, p.pos, (p.flags & 32) == 0, (p.flags & 1) != 0);
                    bodies.Add(shape);
                    if (displayed && p.avatar) { shape.feet = p.avatar.transform.position; bodies.Add(shape); }
                }
        }
        UdpClient sock, beaconSock; Thread rx, beaconRx; volatile bool alive;
        readonly ConcurrentQueue<(IPEndPoint from, byte[] data)> inbox = new ConcurrentQueue<(IPEndPoint, byte[])>();
        readonly Dictionary<byte, Peer> peers = new Dictionary<byte, Peer>();
        public static IEnumerable<Vector3> RemotePositions
        {
            get
            {
                if (!I) yield break;
                foreach (var peer in I.peers.Values)
                    if (peer.hasPosition && (!peer.avatar || peer.avatar.activeInHierarchy)) yield return peer.pos;
            }
        }
        readonly Dictionary<byte, SidLook> pendingLooks = new Dictionary<byte, SidLook>();   // outfits of visitors whose first State hasn't arrived
        readonly Dictionary<string, (IPEndPoint ep, string name, float seen, int players)> found = new Dictionary<string, (IPEndPoint, string, float, int)>();
        IPEndPoint hostEP; byte myId; byte nextId = 2; float sendTimer, beaconTimer, clockTimer;
        float nameTimer; SidPlayerIdentity.Player localIdentity;
        public GameObject avatarPrefab;
        public GameObject[] heroPrefabs;
        // voice
        AudioClip mic; int micPos; bool talking; ushort voiceSeq;
        static readonly List<string> chatLog = new List<string>();

        class Peer
        {
            public SidPlayerIdentity.Player identity;
            public uint sequence, epoch;
            public Vector3 travel;
            public CapsuleCollider contact;
            public bool hasPosition;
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
            var body = SidUI.Modal("Visit a friend", out root, 1000, 760, "Play together on the same network — towns open nearby show up by themselves", () => { SidWindows.CloseTop(); });
            SidWindows.Track(root);                        // Esc closes the lobby too
            var col = SidUI.VStack(body, 16); col.Fill();
            SidUI.Label(col, "<b>Host</b> — open your town so a friend can walk in. Start or continue your game, then press <b>Open my town</b> in the pause menu… or right here:", 24, SidUI.Body, SidUI.InkSoft).rectTransform.Size(0, 70);
            SidUI.Button(col, "Open my town and start playing", () => { SidWindows.CloseTop(); I.Host(); if (SidSave.HasSave) SidGame.I.Continue(); else SidGame.I.NewGame(SidSave.Settings.playerName, new SidLook()); }, SidUI.Style.Primary, 26, 0, 68);
            SidUI.Label(col, "<b>Join</b> — towns open on your network:", 24, SidUI.Body, SidUI.InkSoft).rectTransform.Size(0, 40);
            var list = SidUI.VStack(col, 10); list.Size(0, 296);
            I.StartCoroutine(I.RefreshList(list, root));
        }

        System.Collections.IEnumerator RefreshList(RectTransform list, GameObject root)
        {
            while (root)
            {
                SidUI.Clear(list);
                var now = Time.unscaledTime;
                var hosts = found.Values.Where(h => now - h.seen < 4).ToList();
                if (hosts.Count == 0) SidUI.Label(list, "Looking for towns nearby… For friends elsewhere, use Play on the title screen with a town code.", 22, SidUI.Body, SidUI.InkSoft).rectTransform.Size(0, 70);
                foreach (var h in hosts)
                {
                    var ep = h.ep;
                    SidUI.Button(list, h.name + "'s Sidney · " + h.players + " here", () => { SidWindows.CloseTop(); Join(ep); }, SidUI.Style.Secondary, 24, 0, 60);
                }
                yield return new WaitForSecondsRealtime(1f);
            }
        }

        // ------------------------------------------------------------ sockets
        void OpenSocket(int port)
        {
            Close();
            string listen = SidSave.Arg("-sidneyClassicListen");
            sock = string.IsNullOrEmpty(listen) ? new UdpClient(port) : new UdpClient(new IPEndPoint(IPAddress.Parse(listen), port));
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
                // load the save first (Continue/NewGame replace SidSave.State at once), so Hello carries the saved outfit
                if (SidSave.HasSave) SidGame.I.Continue(); else SidGame.I.NewGame(SidSave.Settings.playerName, new SidLook());
                Send(host, Msg.Hello, w => { w.Write(SidSave.Settings.playerName); WriteLook(w, SidSave.State.look); w.Write(ContactProtocol); });
                SidHUD.I?.Toast("Knocking on your friend's door…", SidUI.Sea);
            }
            catch (Exception e) { Debug.LogWarning(e); }
        }

        void Close()
        {
            contactSent.Clear(); contactSequence = contactAck = 0; contactWarp = true;
            contactEpoch = 1; appliedEpoch = 0;
            contactTravel = Vector3.zero; contactObservedValid = false;
            alive = false;
            try { sock?.Close(); } catch { }
            sock = null;
            SidPlayerIdentity.Leave(this); localIdentity = null;
            nameTimer = 0;
            foreach (var p in peers.Values) { SidPlayerIdentity.Leave(p); DropAvatar(p); }
            peers.Clear(); pendingLooks.Clear(); Connected = IsHost = false;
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

        // The look always ends its message, so the worn model id (Update 2.0) is simply appended: older builds stop
        // reading before it, and a look from an older build has no id (they all wear Alex now).
        static void WriteLook(BinaryWriter w, SidLook l)
        {
            w.Write((byte)l.hair); w.Write((byte)l.skin); w.Write((byte)l.hero);
            foreach (var c in new[] { l.hairColor, l.top, l.bottom }) { w.Write((byte)(c.r * 255)); w.Write((byte)(c.g * 255)); w.Write((byte)(c.b * 255)); }
            w.Write(SidLooks.ModelId(l));
        }
        static SidLook ReadLook(BinaryReader r)
        {
            var l = new SidLook { hair = r.ReadByte(), skin = r.ReadByte(), hero = r.ReadByte() };
            Color C() => new Color(r.ReadByte() / 255f, r.ReadByte() / 255f, r.ReadByte() / 255f);
            l.hairColor = C(); l.top = C(); l.bottom = C();
            if (r.BaseStream.Position < r.BaseStream.Length) { try { l.modelId = r.ReadString(); } catch (EndOfStreamException) { } }
            return l;
        }
        /// <summary>The player changed outfits: tell everyone in town (SidPlayer.SetModel calls this).</summary>
        public static void LookChanged()
        {
            if (!I || !I.Connected || I.sock == null) return;
            var look = SidSave.State.look;
            I.Broadcast(Msg.Look, w => { w.Write(I.myId); WriteLook(w, look); });
        }

        // ------------------------------------------------------------ frame
        void Update()
        {
            while (inbox.TryDequeue(out var m)) Handle(m.from, m.data);
            if (!Connected && !IsHost) return;
            float dt = Time.unscaledDeltaTime;
            localIdentity = localIdentity ?? SidPlayerIdentity.Join(this, true, SidSave.Settings.playerName);
            if (localIdentity.Name != SidSave.Settings.playerName) SidPlayerIdentity.Rename(localIdentity, SidSave.Settings.playerName);
            sendTimer -= dt;
            nameTimer -= dt;
            var pl = SidPlayer.I;
            if (pl) localIdentity.Move(pl.transform.position, pl.transform, pl.body, SidGame.I && SidGame.I.Started, pl.InVehicle || pl.RidingIn, pl.InInterior);
            if (sendTimer <= 0 && pl && sock != null)
            {
                sendTimer = 1f / 15f;
                var p = pl.transform.position; float y = pl.transform.eulerAngles.y;
                float spd = pl.body && pl.body.animator ? pl.body.animator.GetFloat("Speed") : 0;
                byte flags = (byte)((pl.IsSeated ? 1 : 0) | (SidDialogue.IsOpen ? 2 : 0) | (pl.body && pl.body.animator && pl.body.animator.GetBool("Dance") ? 4 : 0) | (pl.GroundSitting ? 8 : 0));
                if (pl.InVehicle || pl.RidingIn) flags |= 32;
                if (pl.body && pl.body.Dancing) flags |= (byte)(((pl.body.DanceStyle - 1) & 3) << 6);     // which dance (keys 3-5)
                uint seq = ++contactSequence;
                bool warp = contactWarp; contactWarp = false;
                if (contactObservedValid && !warp) contactTravel += p - contactObserved;
                contactObserved = p; contactObservedValid = true;
                if (!IsHost) contactSent[seq] = contactTravel;
                Broadcast(Msg.State, w => { w.Write(myId); w.Write(p.x); w.Write(p.y); w.Write(p.z); w.Write(y); w.Write(spd); w.Write(flags); w.Write(SidSave.Settings.playerName); w.Write(seq); w.Write(warp); w.Write(contactEpoch); w.Write(contactTravel.x); w.Write(contactTravel.y); w.Write(contactTravel.z); });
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
                if (clockTimer <= 0) { clockTimer = 5; var s = SidSave.State; Broadcast(Msg.Clock, w => { w.Write(s.day); w.Write(s.minutes); w.Write((byte)s.weather); WriteWeather(w); }); }
            }
            // remote avatars
            foreach (var p in peers.Values.ToList())
            {
                if (!Connected && !IsHost) break;
                if (Time.unscaledTime - p.lastSeen > 8) { RemovePeer(p); continue; }
                if (!p.avatar) SpawnAvatar(p);
                if (!p.avatar) continue;
                var t = p.avatar.transform;
                t.position = Vector3.Lerp(t.position, p.pos, 1 - Mathf.Exp(-10 * dt));
                t.rotation = Quaternion.Slerp(t.rotation, Quaternion.Euler(0, p.yaw, 0), 1 - Mathf.Exp(-10 * dt));
                p.body.Move(p.speed);
                if ((p.flags & 8) != 0) p.body.SitAt(t, 0, true); else p.body.Sit((p.flags & 1) != 0);
                p.body.Talk((p.flags & 2) != 0); p.body.Dance((p.flags & 4) != 0, 1 + ((p.flags >> 6) & 3));
                p.identity = p.identity ?? SidPlayerIdentity.Join(p, false, p.name);
                if (p.identity.Name != p.name) SidPlayerIdentity.Rename(p.identity, p.name);
                p.identity.Move(t.position, t, p.body, p.hasPosition);
                SidPlayerContacts.UpdateProxy(p.contact, SidPlayerContacts.Shape(p.id, p.pos, p.hasPosition && (p.flags & 32) == 0, (p.flags & 1) != 0));
            }
            Voice();
        }

        // Update 2.0 weather sync: the host's weather choice and where its sky is heading ride after the old Clock
        // fields (older clients stop reading before them; from an older host there is nothing more to read).
        static void WriteWeather(BinaryWriter w)
        {
            if (!SidWeather.I) return;
            SidWeather.I.NetState(out byte choice, out float rain, out float cloud, out float over);
            w.Write((byte)'W'); w.Write(choice); w.Write(rain); w.Write(cloud); w.Write(over);
        }
        static void ReadWeather(BinaryReader r)
        {
            var st = r.BaseStream;
            if (st.Length - st.Position < 14 || r.ReadByte() != (byte)'W') return;
            int choice = r.ReadByte(); float rain = r.ReadSingle(), cloud = r.ReadSingle(), over = r.ReadSingle();
            if (SidWeather.I) SidWeather.I.SetRemote(choice, rain, cloud, over);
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
                        p.name = r.ReadString(); var hello = ReadLook(r);
                        if (r.BaseStream.Position >= r.BaseStream.Length || r.ReadString() != ContactProtocol)
                        { Send(from, Msg.VersionMismatch, w => w.Write("Update every copy of Sidney Harbour before joining this town.")); break; }
                        p.lastSeen = Time.unscaledTime; peers[p.id] = p;
                        if (p.avatar && SidLooks.ModelId(hello) != SidLooks.ModelId(p.look)) DropAvatar(p);   // came back in another outfit
                        p.look = hello;
                        var s = SidSave.State;
                        Send(from, Msg.Welcome, w => { w.Write(p.id); w.Write(s.day); w.Write(s.minutes); w.Write((byte)s.weather); w.Write(SidSave.Settings.playerName); WriteLook(w, s.look); w.Write(ContactProtocol); });
                        clockTimer = 0;                      // the clock and the weather go out to the visitor right away
                        // outfits (Update 2.0): everyone already here learns the visitor's look, and the visitor learns theirs
                        var newcomer = p;
                        Broadcast(Msg.Look, w => { w.Write(newcomer.id); WriteLook(w, newcomer.look); }, newcomer.id);
                        foreach (var q in peers.Values) if (q.id != newcomer.id) { var other = q; Send(from, Msg.Look, w => { w.Write(other.id); WriteLook(w, other.look); }); }
                        SidHUD.I?.Toast(p.name + " has come to visit!", SidUI.Coral, 5);
                        SidAudio.Play(SidAudio.Done, 0.6f);
                        break;
                    }
                    case Msg.Welcome when !IsHost:
                    {
                        myId = r.ReadByte(); var s = SidSave.State; s.day = r.ReadInt32(); s.minutes = r.ReadSingle(); s.weather = r.ReadByte();
                        var host = new Peer { id = 1, ep = hostEP, name = r.ReadString(), lastSeen = Time.unscaledTime }; host.look = ReadLook(r);
                        if (r.BaseStream.Position >= r.BaseStream.Length || r.ReadString() != ContactProtocol)
                        { Close(); SidHUD.I?.Toast("Update every copy of Sidney Harbour before joining this town.", SidUI.Coral, 8); break; }
                        peers[1] = host; Connected = true;
                        LookChanged();                              // now that we have an id, make sure our look is current
                        SidHUD.I?.Toast("Welcome to " + host.name + "'s Sidney!", SidUI.Coral, 5);
                        break;
                    }
                    case Msg.State:
                    {
                        byte id = r.ReadByte();
                        if (!IsHost && !from.Equals(hostEP)) break;
                        if (id == myId && !IsHost)
                        {
                            var accepted = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                            r.ReadSingle(); r.ReadSingle(); r.ReadByte(); r.ReadString(); uint ack = r.ReadUInt32();
                            bool wasWarp = r.ReadBoolean(); uint ackEpoch = r.ReadUInt32();
                            if (ackEpoch == contactEpoch && ack > contactAck && contactSent.TryGetValue(ack, out var sent) && SidPlayer.I)
                            {
                                contactAck = ack; contactAccepted = accepted; var before = SidPlayer.I.transform.position;
                                var unsent = before - contactObserved;
                                SidPlayer.I.Navigation.Correct(accepted + contactTravel - sent + unsent, wasWarp || appliedEpoch != ackEpoch);
                                appliedEpoch = ackEpoch;
                                var shift = SidPlayer.I.transform.position - before;
                                contactObserved += shift;
                                foreach (var key in contactSent.Keys.ToArray())
                                    if (key <= ack) contactSent.Remove(key);
                            }
                            break;
                        }
                        if (id == myId) break;
                        if (!peers.TryGetValue(id, out var p))
                        {
                            if (IsHost) break;
                            p = new Peer { id = id, name = "Friend" }; peers[id] = p;
                            if (pendingLooks.TryGetValue(id, out var early)) { p.look = early; pendingLooks.Remove(id); }
                        }
                        if (IsHost && !from.Equals(p.ep)) break;
                        var requested = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); p.yaw = r.ReadSingle(); p.speed = r.ReadSingle(); p.flags = r.ReadByte();
                        p.name = r.ReadString(); uint sequence = r.ReadUInt32(); bool warp = r.ReadBoolean(); uint epoch = r.ReadUInt32();
                        var travel = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        if (sequence <= p.sequence || float.IsNaN(requested.x + requested.y + requested.z) || float.IsInfinity(requested.sqrMagnitude)
                            || float.IsNaN(travel.x + travel.y + travel.z) || float.IsInfinity(travel.sqrMagnitude)) break;
                        p.sequence = sequence;
                        // Every datagram carries the warp generation, so a lost door/spawn packet
                        // cannot turn the following absolute pose into ordinary walking input.
                        warp |= p.epoch != epoch; p.epoch = epoch;
                        if (IsHost)
                        {
                            contactPeers.Clear(); ContactBodies(contactPeers);
                            if (SidPlayer.I) contactPeers.Add(SidPlayerContacts.Shape(myId, SidPlayer.I.transform.position, SidPlayerContacts.LocalSolid, SidPlayer.I.IsSeated));
                            var shape = SidPlayerContacts.Shape(id, p.hasPosition ? p.pos : requested, (p.flags & 32) == 0, (p.flags & 1) != 0);
                            if (warp || !p.hasPosition)
                            { shape.feet = requested; p.pos = SidPlayerContacts.Free(shape, contactPeers); }
                            else p.pos = SidPlayerContacts.Accept(shape, Vector3.ClampMagnitude(travel - p.travel, 3), requested.y, contactPeers);
                            p.travel = travel;
                            Broadcast(Msg.State, w => { w.Write(id); w.Write(p.pos.x); w.Write(p.pos.y); w.Write(p.pos.z); w.Write(p.yaw); w.Write(p.speed); w.Write(p.flags); w.Write(p.name); w.Write(sequence); w.Write(warp); w.Write(epoch); w.Write(travel.x); w.Write(travel.y); w.Write(travel.z); });
                        }
                        else p.pos = requested;
                        p.hasPosition = true;
                        p.lastSeen = Time.unscaledTime;
                        break;
                    }
                    case Msg.VersionMismatch when !IsHost:
                        if (from.Equals(hostEP)) { string why = r.ReadString(); Close(); SidHUD.I?.Toast(why, SidUI.Coral, 8); }
                        break;
                    case Msg.Chat:
                    {
                        byte id = r.ReadByte(); string text = r.ReadString();
                        if (peers.TryGetValue(id, out var p)) { if (p.avatar) SidHUD.I?.Bark(p.avatar.transform, text, 6); chatLog.Add(p.name + ": " + text); SidAudio.Play("chat", 0.4f, true); }
                        Relay(data, id);
                        break;
                    }
                    case Msg.Voice when !SidOnline.PersonalTown:
                    {
                        byte id = r.ReadByte(); r.ReadUInt16(); int n = r.ReadUInt16(); var bytes = r.ReadBytes(n);
                        if (peers.TryGetValue(id, out var p)) for (int i = 0; i < bytes.Length; i++) { p.ring[p.writePos] = MuLawDecode(bytes[i]); p.writePos = (p.writePos + 1) % p.ring.Length; }
                        Relay(data, id);
                        break;
                    }
                    case Msg.Clock when !IsHost:
                    {
                        var s = SidSave.State; s.day = r.ReadInt32(); float m = r.ReadSingle(); if (Mathf.Abs(m - s.minutes) > 2) s.minutes = m; s.weather = r.ReadByte();
                        ReadWeather(r);
                        break;
                    }
                    case Msg.Bye:
                    {
                        byte id = r.ReadByte(); if (peers.TryGetValue(id, out var p)) RemovePeer(p);
                        Relay(data, id);
                        break;
                    }
                    case Msg.Look:
                    {
                        byte id = r.ReadByte(); if (id == myId) break;
                        if (!peers.ContainsKey(id) && !IsHost) pendingLooks[id] = ReadLook(r);     // another visitor we haven't seen move yet
                        else if (peers.TryGetValue(id, out var p))
                        {
                            var look = ReadLook(r);
                            bool changed = SidLooks.ModelId(look) != SidLooks.ModelId(p.look);
                            p.look = look;
                            if (changed && p.avatar) DropAvatar(p);           // re-dressed on the next frame
                        }
                        Relay(data, id);
                        break;
                    }
                }
            }
        }

        /// <summary>Take a friend's avatar away so Update dresses them again (their outfit changed).</summary>
        void DropAvatar(Peer p)
        {
            if (p.voice && p.voice.clip) Destroy(p.voice.clip);
            if (p.avatar) Destroy(p.avatar);
            p.avatar = null; p.body = null; p.voice = null;
        }

        void SpawnAvatar(Peer p)
        {
            if (!SidPlayer.I) return;
            // the friend's worn model from the wardrobe catalog; Alex (the built-in hero) otherwise
            string model = SidLooks.ModelId(p.look);
            SidCharacter worn = null;
            if (model != SidLooks.DefaultModel && SidCharacterCatalog.IsWearable(model))
            {
                worn = SidCharacterCatalog.Spawn(model, null, SidPlayer.I.PlayerController, out var why);
                if (!worn) Debug.LogWarning("co-op: " + p.name + "'s outfit " + model + ": " + why);
            }
            if (worn)
            {
                p.avatar = worn.gameObject;
                p.avatar.transform.SetPositionAndRotation(p.pos, Quaternion.Euler(0, p.yaw, 0));
                p.avatar.SetActive(true);
            }
            else
            {
                GameObject prefab = null;
                if (heroPrefabs != null) foreach (var h in heroPrefabs) if (h && h.GetComponent<SidCharacter>() && h.GetComponent<SidCharacter>().castId == SidLooks.DefaultModel) prefab = h;
                if (!prefab && heroPrefabs != null && heroPrefabs.Length > 0) prefab = heroPrefabs[0];
                if (!prefab) prefab = avatarPrefab ? avatarPrefab : (SidGame.I ? SidGame.I.player.body.gameObject : null);
                if (!prefab) return;
                var holder = new GameObject("Classic avatar staging"); holder.SetActive(false);
                p.avatar = Instantiate(prefab, holder.transform, false);
                SidCharacterCatalog.Strip(p.avatar);
                p.avatar.SetActive(false); p.avatar.transform.SetParent(null, false);
                p.avatar.transform.SetPositionAndRotation(p.pos, Quaternion.Euler(0, p.yaw, 0));
                p.avatar.SetActive(true); Destroy(holder);
            }
            p.avatar.name = "Friend " + p.name;
            p.contact = SidPlayerContacts.Proxy(p.avatar.transform);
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
        }

        void RemovePeer(Peer p)
        {
            bool hostLeft = !IsHost && p.id == 1;
            SidPlayerIdentity.Leave(p);
            DropAvatar(p);
            peers.Remove(p.id);
            SidHUD.I?.Toast(p.name + " has gone home", SidUI.Sea);
            if (hostLeft) Close();
        }

        // ------------------------------------------------------------ chat & voice
        public static void OpenChat()
        {
            if (SidTutorial.Active) { SidTutorial.OpenChat(); return; }     // the tutorial's practice chat
            if (SidMystery.Team != null) { MysChat.Open(); return; }        // on a Mystery Club team: the team's chat (it leads on to the town's)
            if (SidOnline.InSession) { SidOnline.OpenChat(); return; }      // Netcode sessions have their own chat
            if ((!I || !I.Connected) && SidChatCommands.Available) { SidChat.Open(); return; }     // admins: chat commands alone in town
            if (!I || !I.Connected) { SidHUD.I?.Toast("Chat works when a friend is visiting (Co-op from the title screen)", SidUI.Sea); return; }
            GameObject root = null;
            var body = SidUI.Modal("Chat", out root, 900, 560, null, SidWindows.CloseTop);
            SidGame.I.SetMode(SidGame.GameMode.Window);
            SidWindows.Track(root);                        // on the window stack, so Esc closes the card too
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
                SidWindows.CloseTop();
            });
            input.ActivateInputField();
        }

        void Voice()
        {
            bool want = !SidOnline.PersonalTown && Connected && Input.GetKey(KeyCode.V) && SidGame.I && (SidGame.I.Mode == SidGame.GameMode.Play || SidGame.I.Mode == SidGame.GameMode.Photo || SidGame.I.Mode == SidGame.GameMode.Overview) && Microphone.devices.Length > 0;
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
