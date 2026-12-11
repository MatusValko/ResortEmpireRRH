using System;

namespace ResortEmpire.Requests
{
    public readonly struct RequestServiceRecord
    {
        [Serializable]
        internal sealed class Snapshot
        {
            public QueuedRequest.Snapshot Queued;
            public double ServiceStartedSeconds;
            public double WaitingEndedSeconds;
            public bool IsCompleted;
        }


        internal Snapshot Capture() => new Snapshot
        {
            Queued = Queued.Capture(), ServiceStartedSeconds = ServiceStartedSeconds,
            WaitingEndedSeconds = WaitingEndedSeconds, IsCompleted = IsCompleted
        };


        internal static RequestServiceRecord Restore(Snapshot snapshot)
        {
            if (snapshot == null || !double.IsFinite(snapshot.ServiceStartedSeconds)
                || !double.IsFinite(snapshot.WaitingEndedSeconds))
                throw new ArgumentException("Invalid service record snapshot.", nameof(snapshot));

            QueuedRequest queued = QueuedRequest.Restore(snapshot.Queued);
            if (snapshot.WaitingEndedSeconds < queued.WaitingSinceSeconds || snapshot.ServiceStartedSeconds < snapshot.WaitingEndedSeconds)
                throw new ArgumentException("Invalid service record timing.", nameof(snapshot));

            return new RequestServiceRecord(queued, snapshot.ServiceStartedSeconds, snapshot.IsCompleted, snapshot.WaitingEndedSeconds);
        }


        public QueuedRequest Queued { get; }

        public double ServiceStartedSeconds { get; }

        public double WaitingEndedSeconds { get; }

        public double WaitingDurationSeconds => WaitingEndedSeconds - Queued.WaitingSinceSeconds;

        public bool IsCompleted { get; }


        internal RequestServiceRecord(QueuedRequest queued, double serviceStartedSeconds, bool isCompleted, double waitingEndedAt)
        {
            Queued = queued;
            ServiceStartedSeconds = serviceStartedSeconds;
            WaitingEndedSeconds = waitingEndedAt;
            IsCompleted = isCompleted;
        }
    }
}
