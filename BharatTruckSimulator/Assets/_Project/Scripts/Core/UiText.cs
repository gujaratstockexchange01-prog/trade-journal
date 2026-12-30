using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace BharatTruck.Core
{
    /// <summary>What the menus say about orders, deliveries and the driver.</summary>
    public static class UiText
    {
        public const string Controls = "STEER WITH THE WHEEL OR THE ARROWS.\nHOLD GAS AND BRAKE.\nDRIVE / REVERSE CHANGES DIRECTION WHEN THE TRUCK STANDS.\n"
            + "AUTO / MANUAL CHANGES THE GEARBOX. WITH MANUAL, HOLD THE CLUTCH AND PRESS GEAR + OR -.\n"
            + "CAM CHANGES THE VIEW. DRAG A FINGER OVER THE ROAD TO LOOK AROUND.\nTAP THE SMALL MAP FOR THE BIG ONE.",
            Work = "1. CHOOSE AN ORDER.\n2. STOP BESIDE THE DIGGER AND PRESS LOAD CARGO.\n3. FOLLOW THE BLUE LINE. DRIVE GENTLY: CARGO FALLS OFF.\n"
            + "4. STOP IN THE YELLOW ZONE AND UNLOAD.\n5. MONEY BUYS UPGRADES AND TRUCKS IN THE GARAGE.\n\n"
            + "STUCK IN MUD OR SAND? USE DIFF: LOCK AND LITTLE GAS.\nFILL DIESEL AT A PUMP. A WORKSHOP REPAIRS THE TRUCK.";

        public static string Rupees(float amount) => "Rs " + amount.ToString("N0", CultureInfo.InvariantCulture);
        public static string Tonnes(float kg) => (kg / 1000f).ToString("0.0", CultureInfo.InvariantCulture) + " T";
        public static string Clock(float seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";

        /// <summary>One row of the job board. refusal: why this truck may not take it, or null.</summary>
        public static string Row(HaulOrder order, Career career, float ratedKg, string refusal)
        {
            bool done = career.Finished(order);
            string stars = done ? "   " + career.Stars[order.Id] + "/3 STARS" : string.Empty;
            return $"{order.Name}   {Rupees(order.PayFor(ratedKg, done))}{stars}\n{CargoMaterial.Of(order.Kind).Name} {Tonnes(order.KgFor(ratedKg))}, {Way(order)}\n"
                + (refusal ?? $"{order.Terms.Name}: MAX LOSS {order.Terms.Loss * 100f:0}%" + (order.Work == OrderKind.Fast ? ", ON TIME OR NOTHING" : string.Empty));
        }

        private static string Way(HaulOrder order) => $"{order.From.ToUpperInvariant()} TO {order.To.ToUpperInvariant()}";

        /// <summary>Everything about an order before it is taken.</summary>
        public static string Brief(HaulOrder order, Career career, float ratedKg, float metres, bool tips, string refusal)
        {
            var job = new HaulJob(order, ratedKg, metres, career.Finished(order));
            CargoMaterial cargo = CargoMaterial.Of(order.Kind);
            var text = new StringBuilder($"{order.Terms.Name}\nCARGO: {cargo.Name}, {Tonnes(job.Kg)}\nFROM {order.From.ToUpperInvariant()} TO {order.To.ToUpperInvariant()}\nDISTANCE: {RoutePlan.Metres(metres)}\n");
            text.Append($"PAY: {Rupees(job.Pay)}\nTIME BONUS WITHIN {Clock(job.BonusSeconds)}\nFAILS AFTER {Clock(job.LimitSeconds)}\nOR WITH MORE THAN {Tonnes(job.LossLimit)} LOST");
            if (order.Terms.Trips > 1) text.Append($"\n{order.Terms.Trips} TRIPS");
            if (cargo.TipLoss > 0f && tips) text.Append("\nSOME BREAKS WHEN TIPPED");
            if (refusal != null) text.Append("\n" + refusal);
            return text.ToString();
        }

        public static string Running(HaulJob job, float gone) =>
            $"{job.Order.Name}   {Rupees(job.Pay)}\n{Tonnes(job.Kg)} {CargoMaterial.Of(job.Order.Kind).Name}, {Way(job.Order)}\nDELIVERED {Tonnes(job.Delivered)}\n"
            + $"TIME {Clock(job.Time)} OF {Clock(job.LimitSeconds)}\nLOST {Tonnes(gone)} OF {Tonnes(job.LossLimit)} ALLOWED";

        /// <summary>Two lines at the top of the job board.</summary>
        public static string Standing(Career career)
        {
            string xp = career.NextLevelXp > 0 ? $"XP {career.Xp} / {career.NextLevelXp}" : $"XP {career.Xp}";
            return $"LEVEL {career.Level} {career.Title}   {xp}   {Rupees(career.Money)}\n{Goal(career)}";
        }

        private static string Goal(Career career)
        {
            CareerGoal goal = career.NextGoal;
            return goal == null ? "ALL GOALS REACHED" : $"GOAL: {goal.Name} {Math.Min(goal.Reached(career), goal.Needed)}/{goal.Needed}, PRIZE {Rupees(goal.Prize)}";
        }

        /// <summary>The driver's card on the main menu.</summary>
        public static string Driver(Career career, string truck, HaulJob job)
        {
            CareerGoal goal = career.NextGoal;
            return $"LEVEL {career.Level}  {career.Title}\nMONEY  {Rupees(career.Money)}\nDELIVERIES  {career.Trips}\nTRUCK  {truck.ToUpperInvariant()}\n"
                + (job != null ? "ORDER UNDER WAY:\n" + job.Order.Name : goal == null ? "ALL GOALS REACHED" : $"NEXT GOAL:\n{goal.Name}");
        }

        /// <summary>The slip after a delivery.</summary>
        public static string Slip(HaulJob job, HaulReceipt r, CareerNews news)
        {
            var text = new StringBuilder($"{job.Order.Name}   {Rupees(r.Total)}\nGOOD CARGO {Tonnes(job.Delivered)} OF {Tonnes(job.Kg)}: {Rupees(r.Base)}\n");
            Part("EXTRA CARGO + ", r.Extra);
            Part("ON TIME + ", r.Bonus);
            Part("OVERLOAD FINE - ", r.Fine);
            Line();
            text.Append($"+ {news.Xp} XP");
            if (news.Level > 0) text.Append($"   LEVEL {news.Level}! + {Rupees(news.LevelPrize)}");
            foreach (CareerGoal goal in news.Goals) text.Append($"\nGOAL {goal.Name} + {Rupees(goal.Prize)}");
            text.Append('\n');
            Lost("FELL OFF", job.LostOnTheWay);
            Lost("BROKEN", job.Spoilt);
            Lost("OUTSIDE THE ZONE", job.Wasted);
            return text.ToString().TrimEnd();

            void Part(string what, float amount)
            {
                if (amount > 0f) text.Append(what + Rupees(amount) + "   ");
            }

            void Line()
            {
                if (r.Extra > 0f || r.Bonus > 0f || r.Fine > 0f) text.Append('\n');
            }

            void Lost(string what, float kg)
            {
                if (kg > 20f) text.Append($"{what} {kg:0} KG   ");
            }
        }

        /// <summary>The lines under the title of the pause screen.</summary>
        public static string Paused(HaulJob job, float fuel, float condition) =>
            (job == null ? "FREE DRIVE" : $"ORDER: {job.Order.Name}, {(job.Loaded ? "UNLOAD AT " + job.Order.To.ToUpperInvariant() : "LOAD AT " + job.Order.From.ToUpperInvariant())}")
            + $"\nDIESEL {fuel:0}%   TRUCK {condition:0}%";
    }
}
