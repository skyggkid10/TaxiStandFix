#if !QUIET
using System;
using System.IO;
#endif
using Game;
using Game.Citizens;
using Game.Common;
using Game.Creatures;
using Game.Objects;
using Game.Pathfind;
using Game.Routes;
using Game.Simulation;
using Game.Tools;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
#if !QUIET
using UnityEngine;
#endif

namespace TaxiStandFix
{
    // The game offers taxi stands to passers-by as a place for a leisure activity they cannot complete there, and
    // they then search for a route over and over. Stands are taken off the list of such places, so nobody is sent;
    // those already on the way are let go. People who want a taxi are not concerned.
    public partial class TaxiStandFixSystem : GameSystemBase
    {
        private SimulationSystem m_Simulation;
        private EndFrameBarrier m_Barrier;
        private EntityQuery m_Diverting;
        private EntityQuery m_Streets;
        // The game rebuilds a street's list when it changes. Only lists written since the last look are gone through.
        private const uint ScanEvery = 128;
        private uint m_NextScan;
        private uint m_ScanVersion;     // 0: go through every list
        // What was taken off (street, spot), to put it back when the mod is switched off.
        private NativeHashSet<int4> m_Removed;
        private JobHandle m_ScanJob;
#if !QUIET
        private const uint LogEvery = 4096;
        private NativeQueue<bool> m_Seen;
        private JobHandle m_LastJob;
        private uint m_Since;
        private long m_TotalCancelled;
        private FpsSystem m_Fps;
        private EntityQuery m_Walkers;
#endif

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Simulation = World.GetOrCreateSystemManaged<SimulationSystem>();
            m_Barrier = World.GetOrCreateSystemManaged<EndFrameBarrier>();
            m_Diverting = GetEntityQuery(
                ComponentType.ReadOnly<Game.Creatures.Resident>(),
                ComponentType.ReadOnly<UpdateFrame>(),
                ComponentType.ReadWrite<Divert>(),
                ComponentType.ReadWrite<PathOwner>(),
                ComponentType.Exclude<Deleted>(),
                ComponentType.Exclude<Temp>());
            m_Streets = GetEntityQuery(
                ComponentType.ReadWrite<ConnectedActivityLocation>(),
                ComponentType.Exclude<Deleted>(),
                ComponentType.Exclude<Temp>());
            m_Removed = new NativeHashSet<int4>(64, Allocator.Persistent);
#if !QUIET
            m_Seen = new NativeQueue<bool>(Allocator.Persistent);
            m_Fps = World.GetOrCreateSystemManaged<FpsSystem>();
            m_Walkers = GetEntityQuery(
                ComponentType.ReadOnly<Game.Creatures.Resident>(),
                ComponentType.ReadOnly<PathOwner>(),
                ComponentType.Exclude<Deleted>(),
                ComponentType.Exclude<Temp>());
#endif
        }

        protected override void OnDestroy()
        {
            m_ScanJob.Complete();
            m_Removed.Dispose();
#if !QUIET
            m_LastJob.Complete();
            m_Seen.Dispose();
#endif
            base.OnDestroy();
        }

        // A loaded game has its list rebuilt in full.
        protected override void OnGameLoadingComplete(Colossal.Serialization.Entities.Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            m_ScanJob.Complete();
            m_Removed.Clear();
            m_NextScan = 0;
            m_ScanVersion = 0;
        }

        private void UpdateSpots(bool on)
        {
            uint frame = m_Simulation.frameIndex;
            if (on)
            {
                if (frame < m_NextScan && m_NextScan - frame <= ScanEvery)
                {
                    return;
                }
                m_NextScan = frame + ScanEvery;
                m_ScanJob = new RemoveSpotsJob
                {
                    m_EntityType = GetEntityTypeHandle(),
                    m_SpotType = GetBufferTypeHandle<ConnectedActivityLocation>(false),
                    m_Stands = GetComponentLookup<TaxiStand>(true),
                    m_Owners = GetComponentLookup<Owner>(true),
                    m_Removed = m_Removed,
                    m_Version = m_ScanVersion
                }.Schedule(m_Streets, JobHandle.CombineDependencies(Dependency, m_ScanJob));
                Dependency = m_ScanJob;
                m_ScanVersion = EntityManager.GlobalSystemVersion;
                return;
            }
            // Switched off: put everything back, once.
            m_NextScan = 0;
            m_ScanVersion = 0;
            m_ScanJob.Complete();
            if (m_Removed.Count == 0)
            {
                return;
            }
            Dependency.Complete();
            using (var removed = m_Removed.ToNativeArray(Allocator.Temp))
            {
                foreach (int4 entry in removed)
                {
                    var street = new Entity { Index = entry.x, Version = entry.y };
                    var spot = new Entity { Index = entry.z, Version = entry.w };
                    if (!EntityManager.Exists(spot) || !EntityManager.Exists(street) || !EntityManager.HasBuffer<ConnectedActivityLocation>(street))
                    {
                        continue;
                    }
                    var spots = EntityManager.GetBuffer<ConnectedActivityLocation>(street);
                    bool present = false;
                    for (int i = 0; i < spots.Length; i++)
                    {
                        present |= spots[i].m_ActivityLocation == spot;
                    }
                    if (!present)
                    {
                        spots.Add(new ConnectedActivityLocation(spot));
                    }
                }
            }
            m_Removed.Clear();
        }

#if !QUIET
        // One line now and then: how many people are on such a detour, and how many were stopped.
        private void Report(uint frame, bool on)
        {
            if (frame >= m_Since && frame - m_Since < LogEvery)
            {
                return;
            }
            m_LastJob.Complete();
            int seen = 0;
            int cancelled = 0;
            while (m_Seen.TryDequeue(out bool stopped))
            {
                seen++;
                if (stopped)
                {
                    cancelled++;
                }
            }
            // Everybody is looked at once every 16 frames.
            uint frames = frame - m_Since;
            string fps = m_Fps.Take();
            if (m_Since != 0 && frame > m_Since && frames < LogEvery * 2)
            {
                m_TotalCancelled += cancelled;
                m_ScanJob.Complete();
                string line = $"mod={(on ? "on" : "off")} standSpotsRemoved={m_Removed.Count} standDetoursNow={seen * 16f / frames:F0} cancelled={cancelled} cancelledTotal={m_TotalCancelled} searchingNow={Searching()} {fps}";
                Mod.log.Info(line);
                try
                {
                    File.AppendAllText(Path.Combine(Application.persistentDataPath, "Logs", "TaxiStandFix.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}\n");
                }
                catch (IOException)
                {
                    // The mod log still has it.
                }
            }
            m_Since = frame;
        }

        // People looking for a route at this moment: those circling are nearly always among them.
        private int Searching()
        {
            int count = 0;
            using (var owners = m_Walkers.ToComponentDataArray<PathOwner>(Allocator.Temp))
            {
                foreach (PathOwner owner in owners)
                {
                    if ((owner.m_State & (PathFlags.Pending | PathFlags.Obsolete)) != 0)
                    {
                        count++;
                    }
                }
            }
            return count;
        }
#endif

        protected override void OnUpdate()
        {
            bool on = Mod.Settings != null && Mod.Settings.EnableMod;
            UpdateSpots(on);
#if QUIET
            if (!on)
            {
                return;
            }
#else
            // With the mod off nothing is changed, but the detours are still counted, to compare.
            Report(m_Simulation.frameIndex, on);
#endif
            // The same 1/16 of the people the game is about to update.
            m_Diverting.ResetFilter();
            m_Diverting.SetSharedComponentFilter(new UpdateFrame(m_Simulation.frameIndex % 16));
            var job = new CancelJob
            {
                m_Cancel = on,
#if !QUIET
                m_Seen = m_Seen.AsParallelWriter(),
#endif
                m_EntityType = GetEntityTypeHandle(),
                m_DivertType = GetComponentTypeHandle<Divert>(false),
                m_PathOwnerType = GetComponentTypeHandle<PathOwner>(false),
                m_Stands = GetComponentLookup<TaxiStand>(true),
                m_Owners = GetComponentLookup<Owner>(true),
                m_Commands = m_Barrier.CreateCommandBuffer().AsParallelWriter()
            };
            // Those sent before their stand was taken off the list.
            Dependency = job.ScheduleParallel(m_Diverting, Dependency);
            m_Barrier.AddJobHandleForProducer(Dependency);
#if !QUIET
            m_LastJob = Dependency;
#endif
        }

        [BurstCompile]
        private struct CancelJob : IJobChunk
        {
            [ReadOnly] public EntityTypeHandle m_EntityType;
            public ComponentTypeHandle<Divert> m_DivertType;
            public ComponentTypeHandle<PathOwner> m_PathOwnerType;
            [ReadOnly] public ComponentLookup<TaxiStand> m_Stands;
            [ReadOnly] public ComponentLookup<Owner> m_Owners;
            public EntityCommandBuffer.ParallelWriter m_Commands;
            public bool m_Cancel;
#if !QUIET
            public NativeQueue<bool>.ParallelWriter m_Seen;
#endif

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                var people = chunk.GetNativeArray(m_EntityType);
                var diverts = chunk.GetNativeArray(ref m_DivertType);
                var owners = chunk.GetNativeArray(ref m_PathOwnerType);
                for (int i = 0; i < chunk.Count; i++)
                {
                    Divert divert = diverts[i];
                    if (divert.m_Purpose != Purpose.Leisure || !AtTaxiStand(divert.m_Target))
                    {
                        continue;
                    }
                    PathOwner owner = owners[i];
                    // A search under way is left to finish; it is caught at a later turn.
                    bool cancel = m_Cancel && (owner.m_State & PathFlags.Pending) == 0;
#if !QUIET
                    m_Seen.Enqueue(cancel);
#endif
                    if (!cancel)
                    {
                        continue;
                    }
                    // What the game does when it drops a detour, plus a new route to the real destination.
                    owner.m_State &= ~(PathFlags.Failed | PathFlags.Divert | PathFlags.DivertObsolete | PathFlags.CachedObsolete);
                    owner.m_State |= PathFlags.Obsolete;
                    owners[i] = owner;
                    diverts[i] = default;
                    m_Commands.RemoveComponent<Divert>(unfilteredChunkIndex, people[i]);
                }
            }

            private bool AtTaxiStand(Entity entity)
            {
                return IsAtTaxiStand(entity, m_Stands, m_Owners);
            }
        }

        [BurstCompile]
        private struct RemoveSpotsJob : IJobChunk
        {
            [ReadOnly] public EntityTypeHandle m_EntityType;
            public BufferTypeHandle<ConnectedActivityLocation> m_SpotType;
            [ReadOnly] public ComponentLookup<TaxiStand> m_Stands;
            [ReadOnly] public ComponentLookup<Owner> m_Owners;
            public NativeHashSet<int4> m_Removed;
            public uint m_Version;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                if (!chunk.DidChange(ref m_SpotType, m_Version))
                {
                    return;
                }
                var streets = chunk.GetNativeArray(m_EntityType);
                var buffers = chunk.GetBufferAccessor(ref m_SpotType);
                for (int i = 0; i < chunk.Count; i++)
                {
                    DynamicBuffer<ConnectedActivityLocation> spots = buffers[i];
                    for (int j = spots.Length - 1; j >= 0; j--)
                    {
                        Entity spot = spots[j].m_ActivityLocation;
                        if (IsAtTaxiStand(spot, m_Stands, m_Owners))
                        {
                            m_Removed.Add(new int4(streets[i].Index, streets[i].Version, spot.Index, spot.Version));
                            spots.RemoveAt(j);
                        }
                    }
                }
            }
        }

        // The activity spot is the stand itself or something belonging to it.
        private static bool IsAtTaxiStand(Entity entity, in ComponentLookup<TaxiStand> stands, in ComponentLookup<Owner> owners)
        {
            for (int depth = 0; depth < 4 && entity != Entity.Null; depth++)
            {
                if (stands.HasComponent(entity))
                {
                    return true;
                }
                entity = owners.TryGetComponent(entity, out Owner owner) ? owner.m_Owner : Entity.Null;
            }
            return false;
        }
    }
}
