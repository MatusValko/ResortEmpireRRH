using System;

using ResortEmpire.Services;

namespace ResortEmpire.Requests
{
    public readonly struct RequestArrival
    {
        [Serializable]
        internal sealed class Snapshot
        {
            public long Id;
            public int WaveNumber;
            public ServiceType Service;
            public double ScheduledTimeSeconds;
        }


        internal Snapshot Capture() => new Snapshot
        {
            Id = Id, WaveNumber = WaveNumber, Service = Service, ScheduledTimeSeconds = ScheduledTimeSeconds
        };


        internal static RequestArrival Restore(Snapshot snapshot)
        {
            if (snapshot == null || snapshot.Id <= 0 || snapshot.WaveNumber <= 0
                || !Enum.IsDefined(typeof(ServiceType), snapshot.Service)
                || !double.IsFinite(snapshot.ScheduledTimeSeconds) || snapshot.ScheduledTimeSeconds < 0d)
                throw new ArgumentException("Invalid request snapshot.", nameof(snapshot));

            return new RequestArrival(snapshot.Id, snapshot.WaveNumber, snapshot.Service, snapshot.ScheduledTimeSeconds);
        }


        public long Id { get; }

        public int WaveNumber { get; }

        public ServiceType Service { get; }

        public double ScheduledTimeSeconds { get; }


        internal RequestArrival(long id, int waveNumber, ServiceType service, double scheduledTimeSeconds)
        {
            Id = id;
            WaveNumber = waveNumber;
            Service = service;
            ScheduledTimeSeconds = scheduledTimeSeconds;
        }
    }
}
