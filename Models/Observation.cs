namespace kcsj.Models
{
    public class Observation
    {
        public string FromPoint { get; set; }
        public string ToPoint { get; set; }
        public double HeightDiff { get; set; }
        public double Distance { get; set; }

        /// <summary>可选测站数，用于按测站数定权。</summary>
        public int? StationCount { get; set; }

        /// <summary>可选自定义权，用于按自定义权定权。</summary>
        public double? CustomWeight { get; set; }

        public Observation(
            string fromPoint,
            string toPoint,
            double heightDiff,
            double distance,
            int? stationCount = null,
            double? customWeight = null)
        {
            FromPoint = fromPoint;
            ToPoint = toPoint;
            HeightDiff = heightDiff;
            Distance = distance;
            StationCount = stationCount;
            CustomWeight = customWeight;
        }
    }
}
