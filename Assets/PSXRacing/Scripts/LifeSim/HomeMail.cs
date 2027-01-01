using System;
using System.Collections.Generic;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE MAIL ON THE DESK (owner, 2026-12-25: "stack of mail (bills, notices, invites, etc)"). The letters are the save's own
    /// (LifeState.mail): the job's, the clubs', the events', the call-outs, the offers and the track times were written there all
    /// along, with no page to read them on. New here: the month's bills come as letters some days before the 1st. No rule
    /// changes: what is owed and when it is taken is LifeRules'.
    /// </summary>
    public static class HomeMail
    {
        /// <summary>What a letter looks like from outside: its place on the desk's sheet of envelopes (PcRoom).</summary>
        public enum Kind { Bill, Notice, Invite, Street, Pizza, Track }

        const string BillHead = "BILL: ";

        public static Kind KindOf(MailItem m)
        {
            string t = m?.subject ?? "";
            bool Has(string w) => t.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0;
            if (t.StartsWith(BillHead, StringComparison.Ordinal)) return Kind.Bill;
            if (Has("TONY'S")) return Kind.Pizza;
            if (Has("BLACKLIST") || Has("YOUR SPOT") || Has("WORD ON THE STREET")) return Kind.Street;
            if (Has("INVITATION") || Has("WELCOME TO") || Has("SIGNED UP")) return Kind.Invite;
            if (Has("TRACK TIMES") || Has("BEATEN ON") || Has("YOUR TIME")) return Kind.Track;
            return Kind.Notice;
        }

        /// <summary>What the letter says. The invitation to the list is worded as it is read, so one from an older save names
        /// the place the list is at now (it spoke of a tab that is gone).</summary>
        public static string Body(MailItem m) => m == null ? "" : m.subject == Blacklist.InviteHead ? Blacklist.InviteLetter : m.body ?? "";

        /// <summary>Who wrote it, as the list prints it.</summary>
        public static string From(MailItem m)
        {
            string t = m?.subject ?? "";
            switch (KindOf(m))
            {
                case Kind.Bill: return "HOUSEHOLD BILLS";
                case Kind.Pizza: return "TONY'S PIZZA";
                case Kind.Street: return "NO RETURN ADDRESS";
                case Kind.Track: return "TRACK TIMES";
            }
            if (t.StartsWith("OFFER", StringComparison.Ordinal)) return "A BUYER";
            if (RaceFootage.MagOfMail(m) is string mag) return RaceFootage.MagName(mag);
            foreach (var c in Clubs.All) if (t.IndexOf(c.name, StringComparison.OrdinalIgnoreCase) >= 0) return c.name;
            foreach (var e in Events.All) if (t.IndexOf(e.name, StringComparison.OrdinalIgnoreCase) >= 0) return e.name;
            return "A NOTICE";
        }

        /// <summary>The month's bills lie in the mail once their day is near. Asked for each time the desk is looked at; a letter is written once.</summary>
        public static void Arrive(LifeState s)
        {
            if (s == null || s.cars == null || s.cars.Count == 0) return;
            if (s.mail == null) s.mail = new List<MailItem>();
            int first = s.day + LifeRules.DaysInMonth(s.day) - LifeRules.DayOfMonth(s.day) + 1;
            string month = LifeRules.MonthNames[LifeRules.MonthOf(first) - 1], due = LifeRules.LogDate(first);
            void Bill(string what, int before, int amount, string about)
            {
                if (amount <= 0 || first - s.day > before) return;
                string subject = BillHead + what + ", " + month;
                foreach (var m in s.mail) if (m != null && m.subject == subject && m.expiresDay == first) return;
                s.mail.Add(new MailItem
                {
                    day = Math.Max(1, first - before), subject = subject, expiresDay = first,
                    body = about + "\n\nAmount due: " + MenuKit.Money(amount) + "\nDue date: " + due + "\n\nIt is taken from your money on that day with the other bills. A bill that cannot be paid costs you 40 points of credit.",
                });
            }
            Bill("RENT", 10, LifeRules.MonthlyHousing(s), "Rent for the house, " + month + ".");
            Bill("CAR INSURANCE", 8, LifeRules.MonthlyInsurance(s), "The premiums for every car in your name, " + month + ".");
            int loans = 0, plans = 0;
            if (s.carLoans != null) foreach (var l in s.carLoans) if (l != null && l.monthsRemaining > 0) loans += l.monthlyPayment;
            if (s.bankLoans != null) foreach (var l in s.bankLoans) if (l != null && l.monthsRemaining > 0) plans += l.monthlyPayment;
            Bill("CAR LOAN", 9, loans, "This month's payment on what you still owe for your cars.");
            Bill("PAYMENT PLAN", 7, plans, "This month's payment on your hospital bills.");
        }

        /// <summary>Every letter that is still good, the newest first.</summary>
        public static List<MailItem> All(LifeState s)
        {
            var list = new List<MailItem>();
            if (s?.mail == null) return list;
            for (int i = s.mail.Count - 1; i >= 0; i--)
            {
                var m = s.mail[i];
                if (m == null || string.IsNullOrEmpty(m.subject) || m.expiresDay > 0 && s.day > m.expiresDay) continue;
                int at = list.Count;
                while (at > 0 && list[at - 1].day < m.day) at--;
                list.Insert(at, m);
            }
            return list;
        }

        public static int Unread(LifeState s)
        {
            int n = 0;
            foreach (var m in All(s)) if (!m.read) n++;
            return n;
        }

        /// <summary>The kinds of the letters not read, the newest first (the desk's stack).</summary>
        public static List<int> UnreadKinds(LifeState s)
        {
            var list = new List<int>();
            foreach (var m in All(s)) if (!m.read) list.Add((int)KindOf(m));
            return list;
        }
    }
}
