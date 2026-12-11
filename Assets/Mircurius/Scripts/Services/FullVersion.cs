using System;

namespace Mircurius.Services
{
    /// <summary>
    /// С 1.4.0 в игре нет покупок: она целиком бесплатная, с рекламой. Магазин (Unity IAP) не подключается,
    /// все режимы открыты, реклама показывается всем. Класс остался как точка входа для режимов сборки
    /// (закрытая альфа, гостевой вход проверяющего) и чтобы прежние вызовы не менялись.
    /// </summary>
    public static class FullVersion
    {
        /// <summary>Реклама показывается всем (в закрытой альфе — нет).</summary>
        public static bool CanShowMenuBanner => !Owned;

#if MIRCURIUS_REVIEW_GUEST
        // Only the verifier goes into the closed Beta.
        const string GuestPasswordDigest = "305264101A1D9CE58F5783F6CC02E162279BE034B60E5D871CEBE3B3FAC7B01A";
        public static bool GuestSession { get; private set; }

        public static bool SignInGuest(string password)
        {
            if (password == null || password.Length != 32) return false;
            using var sha = System.Security.Cryptography.SHA256.Create();
            var digest = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(password));
            if (BitConverter.ToString(digest).Replace("-", "") != GuestPasswordDigest) return false;
            GuestSession = true;
            Changed?.Invoke();
            return true;
        }
#endif

#if MIRCURIUS_CLOSED_ALPHA
        public static bool Owned => true;
#else
        /// <summary>Покупок нет — «купленной» версии не бывает.</summary>
        public static bool Owned => false;
#endif
        public static bool TrialPending => false;
        /// <summary>Все режимы открыты всем.</summary>
        public static bool Unlocked => true;
        public static bool Busy => false;

        /// <summary>Изменилось состояние (гостевой вход в проверочной сборке).</summary>
        public static event Action Changed;

        public static void Init() { }
    }
}
