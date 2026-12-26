using System;
using GrannyCoop.Net;
using GrannyCoop.Players;
using UnityEngine;
using UnityEngine.AI;

namespace GrannyCoop.World
{
    /// <summary>Replays the world changes made by other players.</summary>
    public static class WorldReplay
    {
        public static void Register() => Session.On(Msg.WorldOps, (sender, reader) =>
        {
            if (!SceneWatcher.InHouse) return;
            WorldCapture.Muted(() => { while (reader.Remaining > 0) Apply(sender, reader); });
        });

        private static void Apply(Player sender, ByteReader reader)
        {
            WorldOp kind = (WorldOp)reader.Byte();
            uint key = reader.UInt();
            switch (kind)
            {
                case WorldOp.SetActive:
                {
                    bool value = reader.Bool();
                    WorldCapture.NoteSwitch(key, kind, 0, value);
                    Trace(sender, kind, key, value);
                    SceneIndex.Find(key)?.SetActive(value);
                    break;
                }
                case WorldOp.SetEnabled:
                case WorldOp.SetKinematic:
                case WorldOp.SetCarving:
                {
                    byte component = reader.Byte();
                    bool value = reader.Bool();
                    WorldCapture.NoteSwitch(key, kind, component, value);
                    Trace(sender, kind, key, value);
                    SetSwitch(kind, SceneIndex.Find(new ComponentKey(key, component)), value);
                    break;
                }
                case WorldOp.SetTag:
                {
                    string tag = reader.Text();
                    Trace(sender, kind, key, tag);
                    GameObject target = SceneIndex.Find(key);
                    if (target != null) target.tag = tag;
                    break;
                }
                case WorldOp.SetName:
                {
                    string name = reader.Text();
                    Trace(sender, kind, key, name);
                    GameObject target = SceneIndex.Find(key);
                    if (target != null) target.name = name;
                    break;
                }
                case WorldOp.Animate:
                {
                    byte component = reader.Byte();
                    string clip = reader.Text();
                    Trace(sender, kind, key, clip);
                    Animation animation = SceneIndex.Find(new ComponentKey(key, component))?.TryCast<Animation>();
                    if (animation == null) break;
                    if (clip.Length == 0) animation.Play();
                    else animation.Play(clip);
                    Versus.GrannyTraps.OnAnimated(animation, clip);
                    break;
                }
                case WorldOp.Destroy:
                {
                    float delay = reader.Float();
                    Trace(sender, kind, key, delay);
                    HeldItems.OnRemoteTake(sender, key);
                    GameObject target = SceneIndex.Find(key);
                    if (target == null) break;
                    Versus.GrannyTraps.OnRemoved(target);
                    UnityEngine.Object.Destroy(target, delay);
                    break;
                }
                case WorldOp.Spawn:
                {
                    string prefab = reader.Text();
                    Vector3 position = reader.Vector();
                    Quaternion rotation = reader.Rotation();
                    Trace(sender, kind, key, prefab);
                    GameObject original = Prefabs.Find(prefab);
                    if (original == null)
                    {
                        CoopLog.Warn($"No prefab called {prefab}");
                        break;
                    }
                    GameObject instance = UnityEngine.Object.Instantiate(original, position, rotation);
                    SceneIndex.AddSpawned(key, instance);
                    PhysicsSync.AddSpawned(key, instance);
                    break;
                }
                case WorldOp.Sound:
                {
                    byte component = reader.Byte();
                    AudioClip clip = Sounds.Find(reader.Text());
                    float volume = reader.Float();
                    SceneIndex.Find(new ComponentKey(key, component))?.TryCast<AudioSource>()?.PlayOneShot(clip,
                        volume);
                    break;
                }
                case WorldOp.PlayerSound:
                {
                    AudioClip clip = Sounds.Find(reader.Text());
                    float volume = reader.Float();
                    PlayerSync.PuppetOf(sender.Id)?.PlaySound(clip, volume);
                    break;
                }
                default:
                    throw new FormatException($"Unknown world change {kind}");
            }
        }

        private static void SetSwitch(WorldOp kind, Component target, bool value)
        {
            if (target == null) return;
            if (kind == WorldOp.SetKinematic) target.Cast<Rigidbody>().isKinematic = value;
            else if (kind == WorldOp.SetCarving) target.Cast<NavMeshObstacle>().carving = value;
            else if (target.TryCast<Behaviour>() is { } behaviour) behaviour.enabled = value;
            else if (target.TryCast<Collider>() is { } collider) collider.enabled = value;
            else if (target.TryCast<Renderer>() is { } renderer) renderer.enabled = value;
        }

        private static void Trace(Player sender, WorldOp kind, uint key, object value) =>
            CoopLog.Trace($"{sender.Name}: {kind} {SceneIndex.Describe(key)} = {value}");
    }
}
