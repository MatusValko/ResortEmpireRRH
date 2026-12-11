using System;

namespace ResortEmpire.Requests
{
    public readonly struct QueuedRequest
    {
        [Serializable]
        internal sealed class Snapshot
        {
            public RequestArrival.Snapshot Request;
            public double WaitingSinceSeconds;
        }


        internal Snapshot Capture() => new Snapshot { Request = Request.Capture(), WaitingSinceSeconds = WaitingSinceSeconds };


        internal static QueuedRequest Restore(Snapshot snapshot)
        {
            if (snapshot == null || !double.IsFinite(snapshot.WaitingSinceSeconds) || snapshot.WaitingSinceSeconds < 0d)
                throw new ArgumentException("Invalid queued request snapshot.", nameof(snapshot));

            return new QueuedRequest(RequestArrival.Restore(snapshot.Request), snapshot.WaitingSinceSeconds);
        }


        public RequestArrival Request { get; }

        public double WaitingSinceSeconds { get; }


        internal QueuedRequest(RequestArrival request, double waitingSinceSeconds)
        {
            Request = request;
            WaitingSinceSeconds = waitingSinceSeconds;
        }
    }
}
