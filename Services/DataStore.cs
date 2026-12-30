using System;
using System.Collections.Generic;
using System.Linq;
using kcsj.I18n;
using kcsj.Models;

namespace kcsj.Services
{
    public static class DataStore
    {
        public static List<KnownPoint> KnownPoints { get; private set; } = new();
        public static List<Observation> Observations { get; private set; } = new();

        public static string DataSource { get; private set; } = "";

        public static string LocalizedDataSource => Localization.Translate(DataSource);

        public static bool HasData
        {
            get
            {
                return KnownPoints.Count > 0 && Observations.Count > 0;
            }
        }

        public static void SetData(
            List<KnownPoint> knownPoints,
            List<Observation> observations,
            string dataSource)
        {
            if (knownPoints == null || knownPoints.Count == 0)
            {
                throw new ArgumentException(Localization.Get("Error_KnownPointsEmptyForSave"));
            }

            if (observations == null || observations.Count == 0)
            {
                throw new ArgumentException(Localization.Get("Error_ObservationsEmptyForSave"));
            }

            KnownPoints = knownPoints.ToList();
            Observations = observations.ToList();
            DataSource = dataSource;

            LogService.AddLog(Localization.Format("Log_DataUpdated", LocalizedDataSource));
            LogService.AddLog(Localization.Format("Log_KnownPointsCount", KnownPoints.Count));
            LogService.AddLog(Localization.Format("Log_ObservationsCount", Observations.Count));
        }

        public static void Clear()
        {
            KnownPoints.Clear();
            Observations.Clear();
            DataSource = "";

            LogService.AddLog(Localization.Get("Log_DataCleared"));
        }
    }
}
