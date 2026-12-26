using System;
using System.Collections.Generic;
using GrannyCoop.Enemies;
using GrannyCoop.Net;
using UnityEngine;

namespace GrannyCoop.World
{
    /// <summary>
    /// Syncs puzzle progress stored in script fields: cut wires, fitted car parts, the sauna and so on. A change on
    /// any machine is copied to all others.
    /// </summary>
    public static class FieldSync
    {
        private enum Rule
        {
            /// <summary>Syncs every change.</summary>
            Always,
            /// <summary>Syncs only false to true. Each game clears the flag itself.</summary>
            OnlySet,
            /// <summary>
            /// Sends only to the machine that runs the creature. Elsewhere nothing would clear the flag.
            /// </summary>
            ToOwner,
        }

        private abstract class Watched
        {
            public string Name;

            public abstract bool Changed();
            public abstract void Write(ByteWriter writer);
            public abstract void Read(ByteReader reader);
        }

        private sealed class Flag : Watched
        {
            public Component Target;
            public FieldRef<bool> Field;
            public Rule Rule;
            public Action<bool> OnReceived;
            private bool known, sent;

            private bool IsHandledHere => Rule != Rule.ToOwner || EnemySync.ShouldThink(Target);

            public Flag Start()
            {
                known = Field.Get(Target);
                return this;
            }

            public override bool Changed()
            {
                if (Target == null) return false;
                bool value = Field.Get(Target);
                if (value == known) return false;
                known = sent = value;
                if (value && !IsHandledHere)
                {
                    known = false;
                    Field.Set(Target, false);
                }
                return value || Rule == Rule.Always;
            }

            public override void Write(ByteWriter writer) => writer.Float(sent ? 1 : 0);

            public override void Read(ByteReader reader)
            {
                bool value = reader.Float() != 0;
                if (Target == null || !IsHandledHere) return;
                bool changed = Field.Get(Target) != value;
                known = value;
                Field.Set(Target, value);
                if (changed) OnReceived?.Invoke(value);
            }
        }

        private sealed class Number : Watched
        {
            public Component Target;
            public FieldRef<float> Field;
            private float known;

            public Number Start()
            {
                known = Field.Get(Target);
                return this;
            }

            public override bool Changed()
            {
                if (Target == null) return false;
                float value = Field.Get(Target);
                if (value == known) return false;
                known = value;
                return true;
            }

            public override void Write(ByteWriter writer) => writer.Float(known);

            public override void Read(ByteReader reader)
            {
                known = reader.Float();
                if (Target != null) Field.Set(Target, known);
            }
        }

        private static readonly List<Watched> watched = new List<Watched>();
        private static readonly ByteWriter changes = new ByteWriter();

        public static void Register() => Session.On(Msg.Fields, (sender, reader) =>
        {
            if (!SceneWatcher.InHouse) return;
            while (reader.Remaining > 0)
            {
                Watched field = watched[reader.Byte()];
                field.Read(reader);
                CoopLog.Trace($"{sender.Name}: progress {field.Name}");
            }
        });

        public static void Build()
        {
            watched.Clear();

            // Front door
            Flags<CheckExitDoor>(Rule.OnlySet, "lampa1ok", "lampa2ok", "planka1Bort", "planka2Bort", "hangLockBort",
                "DpadlockBort", "batteryLockOk", "extremeLockOk");
            // Car and garage
            Flags<checkTheCar>(Rule.OnlySet, "batteryOK", "topplockOK", "sparkplugOK", "fuelOK");
            Numbers<checkTheCar>("topplocksskruvar");
            Flags<openDoors>(Rule.OnlySet, "garageportLock");
            Flags<carFrontSensor>(Rule.OnlySet, "garagedoorOpen");
            Flags<fillingFuel>(Rule.OnlySet, "noMoreFill");
            Flags<reverseCar>(Rule.OnlySet, "reverse1Played");
            // Screwed plates
            Flags<skruvplatta>(Rule.OnlySet, "skruv1", "skruv2");
            Flags<skruvplattaOutside>(Rule.OnlySet, "skruv1", "skruv2", "skruv3", "skruv4");
            Numbers<screwsSpiderCellar>("countScrews");
            // Guillotine, well, playhouse and painting
            Flags<giljotinTrigger>(Rule.OnlySet, "meloninPlace");
            Flags<playerVevar>(Rule.OnlySet, "vevInPlace", "noMoreVev");
            Flags<PickUp>(Rule.OnlySet, "kugg1OK", "kugg2OK");
            Flags<startNewDay>(Rule.OnlySet, "tavelbit1", "tavelbit2", "tavelbit3", "tavelbit4",
                "allaTavelbitarOnPlace");
            // There is only one shotgun, and it stays loaded when it changes hands.
            Flags<PickUp>(Rule.Always, "oldShotgunLoaded");
            Flags<DeliverShotgunParts>(Rule.OnlySet, "shotgunPart1", "shotgunPart2", "shotgunPart3");
            // Attic, prison and spider cellar
            Flags<spiderControll>(Rule.Always, "foodTime", "spiderStartEat", "spiderInNest");
            Flags<spiderControll>(Rule.OnlySet, "spiderDead");
            Flags<MomSpiderHead>(Rule.ToOwner, "getShot");
            Flags<CrowControl>(Rule.OnlySet, "burdoorIsOpen", "CrowStartEat", "shootInBur", "crowGetShoot");
            Flags<prisonDoorOpenClose>(Rule.OnlySet, "sprint1Bort", "sprint2Bort");
            Flags<cameraSeeTrigger>(Rule.OnlySet, "camActivated");
            Flags<checkIronDoors>(Rule.OnlySet, "spinnLockOK", "padlockOK", "chainsOK");
            Flags<SkjutplattaDoor>(Rule.OnlySet, "doorUnlocked", "doorUnlockedArrow");
            Flags<UseRemote>(Rule.OnlySet, "doorUnlocked");
            Flags<placePlanka>(Rule.Always, "holeOpen");
            Flags<momCrawl>(Rule.OnlySet, "momDead");
            // Granny being hit, and the sauna
            Flags<EnemyAIGranny>(Rule.OnlySet, "hitByArrow", "hitByGun", "hitByCar", "hitByPepperStart", "freeze",
                "bastuKilled");
            Flags<EnemyAIGranny>(Rule.Always, "bastuswitchOn", "bastuBomNere", "hitByPepper");
            Flags<LittleSantaController>(Rule.OnlySet, "getHit");

            // Cutting a wire also turns the lamp above the front door green.
            PickUp use = SceneIndex.Script<PickUp>();
            WhenReceived("CheckExitDoor.lampa1ok", _ => TurnGreen(use.LampaDoor1));
            WhenReceived("CheckExitDoor.lampa2ok", _ => TurnGreen(use.LampaDoor2));

            // The game only checks all three when one is removed. Two at the same moment would leave the doors shut.
            checkIronDoors cellar = SceneIndex.Script<checkIronDoors>();
            foreach (string part in new[] { "spinnLockOK", "padlockOK", "chainsOK" })
                WhenReceived("checkIronDoors." + part, _ => cellar.checkIrondoors());

            spiderControll spider = SceneIndex.Script<spiderControll>();
            WhenReceived("spiderControll.spiderDead", _ => spider.spider2AnimHolder.Play("die"));
            WhenReceived("spiderControll.spiderStartEat", eats => { if (!eats) spider.meatOnPlate.SetActive(false); });

            LittleSantaController santa = SceneIndex.Script<LittleSantaController>();
            WhenReceived("LittleSantaController.getHit", _ => santa.GetHit = true); // Makes him fall over.

            CoopLog.Info($"Watching {watched.Count} progress values");
        }

        /// <summary>Sends every value that changed since the last frame.</summary>
        public static void Update()
        {
            changes.Clear();
            for (int i = 0; i < watched.Count; i++)
            {
                if (!watched[i].Changed()) continue;
                changes.Byte((byte)i);
                watched[i].Write(changes);
                CoopLog.Trace($"sent progress {watched[i].Name}");
            }
            if (changes.Length > 0) Session.Broadcast(Msg.Fields, changes);
        }

        private static void WhenReceived(string name, Action<bool> reaction) =>
            ((Flag)watched.Find(field => field.Name == name)).OnReceived = reaction;

        private static void TurnGreen(GameObject lamp) => lamp.GetComponent<Renderer>().material.color = Color.green;

        private static void Flags<T>(Rule rule, params string[] fields) where T : Component
        {
            foreach (T script in SceneIndex.Scripts<T>())
            {
                foreach (string field in fields)
                {
                    watched.Add(new Flag { Name = $"{typeof(T).Name}.{field}", Target = script,
                        Field = new FieldRef<bool>(typeof(T), field), Rule = rule }.Start());
                }
            }
        }

        private static void Numbers<T>(params string[] fields) where T : Component
        {
            foreach (T script in SceneIndex.Scripts<T>())
            {
                foreach (string field in fields)
                {
                    watched.Add(new Number { Name = $"{typeof(T).Name}.{field}", Target = script,
                        Field = new FieldRef<float>(typeof(T), field) }.Start());
                }
            }
        }
    }
}
