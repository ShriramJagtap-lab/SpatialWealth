using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SpatialWealth
{
    public enum MarketScenario
    {
        Neutral = 0,
        BullRally = 1,
        HighVolatilityDip = 2
    }

    public enum TimeframeRange
    {
        ThreeMonths = 3,
        SixMonths = 6,
        OneYear = 12
    }

    [Serializable]
    public class SubHoldingData
    {
        public string ticker;
        public string label;
        public float value;
        public float changePct;
    }

    [Serializable]
    public class AssetClassData
    {
        public string id;
        public string name;
        public string subtitle;
        public float currentValue;
        public float costBasis;
        public float gainLossPercent;
        public float volatilityIndex;
        public float monthlyBudgetTarget;
        public float monthlyActual;
        public float orbitRadius;
        public float orbitSpeed;
        public float orbitInclinationDeg;
        public float initialAngleDeg;
        public string accentHex;
        public float[] history;
        public SubHoldingData[] subHoldings;

        [NonSerialized] public float baseValue;
        [NonSerialized] public float baseGainLoss;
        [NonSerialized] public float baseVolatility;
        [NonSerialized] public float[] baseHistory;
        [NonSerialized] public float allocationPercent;
    }

    [Serializable]
    public class PortfolioSnapshot
    {
        public string accountHolder;
        public string currencySymbol;
        public float monthlyBudgetTotal;
        public float monthlySpendTotal;
        public string[] months;
        public AssetClassData[] assets;

        public float TotalNetWorth
        {
            get
            {
                float sum = 0f;
                if (assets == null) return 0f;
                foreach (var a in assets) sum += a.currentValue;
                return sum;
            }
        }

        public float TotalCostBasis
        {
            get
            {
                float sum = 0f;
                if (assets == null) return 0f;
                foreach (var a in assets) sum += a.costBasis;
                return sum;
            }
        }

        public float TotalGainLossPercent
        {
            get
            {
                float basis = TotalCostBasis;
                if (basis <= 0.01f) return 0f;
                return ((TotalNetWorth - basis) / basis) * 100f;
            }
        }
    }

    public static class PortfolioRepository
    {
        public static PortfolioSnapshot LoadPortfolio()
        {
            string json = null;
            string streamingPath = Path.Combine(Application.streamingAssetsPath, "portfolio_data.json");
            if (File.Exists(streamingPath))
            {
                json = File.ReadAllText(streamingPath);
            }

            PortfolioSnapshot snapshot = !string.IsNullOrEmpty(json)
                ? JsonUtility.FromJson<PortfolioSnapshot>(json)
                : CreateFallbackSnapshot();

            if (snapshot == null || snapshot.assets == null || snapshot.assets.Length == 0)
            {
                snapshot = CreateFallbackSnapshot();
            }

            CacheBaseValues(snapshot);
            RecalculateAllocations(snapshot);
            return snapshot;
        }

        public static void ApplyScenario(PortfolioSnapshot snapshot, MarketScenario scenario)
        {
            if (snapshot?.assets == null) return;

            foreach (var asset in snapshot.assets)
            {
                float valueMult = 1f;
                float volShift = 0f;

                if (scenario == MarketScenario.BullRally)
                {
                    valueMult = asset.id switch
                    {
                        "equities" => 1.18f,
                        "alts" => 1.28f,
                        "gold" => 1.05f,
                        "debt" => 1.02f,
                        _ => 1.01f
                    };
                    volShift = -0.14f;
                }
                else if (scenario == MarketScenario.HighVolatilityDip)
                {
                    valueMult = asset.id switch
                    {
                        "equities" => 0.84f,
                        "alts" => 0.72f,
                        "gold" => 1.12f,
                        "debt" => 0.99f,
                        _ => 1.02f
                    };
                    volShift = asset.id == "cash" ? 0.02f : 0.30f;
                }

                asset.currentValue = Mathf.Round(asset.baseValue * valueMult);
                asset.gainLossPercent = asset.costBasis > 0f
                    ? ((asset.currentValue - asset.costBasis) / asset.costBasis) * 100f
                    : asset.baseGainLoss;
                asset.volatilityIndex = Mathf.Clamp01(asset.baseVolatility + volShift);

                if (asset.baseHistory != null && asset.history != null && asset.history.Length == asset.baseHistory.Length)
                {
                    int n = asset.baseHistory.Length;
                    for (int i = 0; i < n; i++)
                    {
                        float t = n > 1 ? (float)i / (n - 1) : 1f;
                        // Blend last few months toward the scenario shock so the spline visually shifts
                        float shockWeight = Mathf.Pow(t, 2.2f);
                        float m = Mathf.Lerp(1f, valueMult, shockWeight);
                        if (scenario == MarketScenario.HighVolatilityDip && i >= n - 4 && asset.id != "cash")
                        {
                            m *= 1f + (i % 2 == 0 ? 0.035f : -0.045f);
                        }
                        asset.history[i] = Mathf.Round(asset.baseHistory[i] * m);
                    }
                }
            }

            RecalculateAllocations(snapshot);
        }

        private static void CacheBaseValues(PortfolioSnapshot snapshot)
        {
            foreach (var asset in snapshot.assets)
            {
                asset.baseValue = asset.currentValue;
                asset.baseGainLoss = asset.gainLossPercent;
                asset.baseVolatility = asset.volatilityIndex;
                if (asset.history != null)
                {
                    asset.baseHistory = (float[])asset.history.Clone();
                }
            }
        }

        public static void RecalculateAllocations(PortfolioSnapshot snapshot)
        {
            float total = Mathf.Max(1f, snapshot.TotalNetWorth);
            foreach (var asset in snapshot.assets)
            {
                asset.allocationPercent = (asset.currentValue / total) * 100f;
            }
        }

        private static PortfolioSnapshot CreateFallbackSnapshot()
        {
            return new PortfolioSnapshot
            {
                accountHolder = "Alex Mercer",
                currencySymbol = "$",
                monthlyBudgetTotal = 8500f,
                monthlySpendTotal = 6420f,
                months = new[] { "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" },
                assets = new[]
                {
                    new AssetClassData
                    {
                        id = "equities", name = "Equities", subtitle = "Global Tech & Index ETFs",
                        currentValue = 148500, costBasis = 124000, gainLossPercent = 19.76f, volatilityIndex = 0.72f,
                        monthlyBudgetTarget = 2600, monthlyActual = 2450, orbitRadius = 1.35f, orbitSpeed = 0.22f,
                        orbitInclinationDeg = 8f, initialAngleDeg = 15f, accentHex = "#22D3EE",
                        history = new float[] { 118200, 121500, 119800, 125400, 129100, 127600, 134200, 138900, 136400, 141800, 145100, 148500 },
                        subHoldings = new[] { new SubHoldingData { ticker = "VTI", label = "Total US Market ETF", value = 74200, changePct = 18.4f } }
                    },
                    new AssetClassData
                    {
                        id = "debt", name = "Debt & Bonds", subtitle = "Treasuries & Corp Yield",
                        currentValue = 78400, costBasis = 75000, gainLossPercent = 4.53f, volatilityIndex = 0.22f,
                        monthlyBudgetTarget = 1400, monthlyActual = 1400, orbitRadius = 1.85f, orbitSpeed = -0.15f,
                        orbitInclinationDeg = -6f, initialAngleDeg = 105f, accentHex = "#8B5CF6",
                        history = new float[] { 74800, 75100, 75400, 75650, 76000, 76350, 76700, 77100, 77450, 77800, 78100, 78400 },
                        subHoldings = new[] { new SubHoldingData { ticker = "SGOV", label = "0-3M US Treasury", value = 42000, changePct = 5.1f } }
                    },
                    new AssetClassData
                    {
                        id = "gold", name = "Gold", subtitle = "Bullion & Inflation Hedge",
                        currentValue = 46200, costBasis = 39800, gainLossPercent = 16.08f, volatilityIndex = 0.41f,
                        monthlyBudgetTarget = 700, monthlyActual = 550, orbitRadius = 2.30f, orbitSpeed = 0.12f,
                        orbitInclinationDeg = 11f, initialAngleDeg = 200f, accentHex = "#F59E0B",
                        history = new float[] { 39900, 40400, 41200, 40900, 41800, 42600, 43100, 43900, 44400, 45100, 45600, 46200 },
                        subHoldings = new[] { new SubHoldingData { ticker = "GLD", label = "Physical Gold Trust", value = 29200, changePct = 17.2f } }
                    },
                    new AssetClassData
                    {
                        id = "cash", name = "Liquid Cash", subtitle = "High-Yield & Checking",
                        currentValue = 52800, costBasis = 52800, gainLossPercent = 4.75f, volatilityIndex = 0.06f,
                        monthlyBudgetTarget = 2800, monthlyActual = 1320, orbitRadius = 0.98f, orbitSpeed = 0.30f,
                        orbitInclinationDeg = -4f, initialAngleDeg = 290f, accentHex = "#10B981",
                        history = new float[] { 48200, 48900, 49400, 49800, 50100, 50600, 51000, 51300, 51700, 52100, 52450, 52800 },
                        subHoldings = new[]
                        {
                            new SubHoldingData { ticker = "HYSA", label = "Reserve Savings 4.75%", value = 41500, changePct = 4.8f },
                            new SubHoldingData { ticker = "CHK", label = "Operating Checking", value = 11300, changePct = 0.1f }
                        }
                    },
                    new AssetClassData
                    {
                        id = "alts", name = "Digital & Alts", subtitle = "REITs & Digital Assets",
                        currentValue = 29100, costBasis = 31400, gainLossPercent = -7.32f, volatilityIndex = 0.91f,
                        monthlyBudgetTarget = 1000, monthlyActual = 700, orbitRadius = 2.68f, orbitSpeed = -0.09f,
                        orbitInclinationDeg = 14f, initialAngleDeg = 55f, accentHex = "#F43F5E",
                        history = new float[] { 32400, 33800, 31900, 30200, 31500, 29800, 28100, 27400, 28900, 29700, 28600, 29100 },
                        subHoldings = new[]
                        {
                            new SubHoldingData { ticker = "VNQ", label = "Commercial REIT Index", value = 16800, changePct = 3.4f },
                            new SubHoldingData { ticker = "IBIT", label = "Spot Bitcoin Trust", value = 12300, changePct = -18.5f }
                        }
                    }
                }
            };
        }
    }
}
