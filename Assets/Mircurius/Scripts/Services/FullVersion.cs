using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Purchasing;

namespace Mircurius.Services
{
    /// <summary>
    /// «Полная версия» — разовая покупка (NonConsumable) через Google Play Billing (Unity IAP 5).
    /// Открывает «Соло», партию дня, сценарии, сильный ИИ и третье судно.
    /// Право на покупку хранится на устройстве и сверяется с магазином при каждом запуске.
    /// </summary>
    public static class FullVersion
    {
        /// <summary>ID товара в Play Console (Монетизация → Товары → Контент, продаваемый в приложении).</summary>
        public const string ProductId = "mircurius_full";
        const string Pref = "mircurius.fullVersion";

        static bool _confirmedFree;
        public static bool CanShowMenuBanner => _confirmedFree && !Busy;

        static bool StoreOwned => PlayerPrefs.GetInt(Pref, 0) == 1;

#if MIRCURIUS_REVIEW_GUEST
        // Only the verifier goes into the closed Beta. A guest session never grants a store purchase.
        const string GuestPasswordDigest = "305264101A1D9CE58F5783F6CC02E162279BE034B60E5D871CEBE3B3FAC7B01A";
        public static bool GuestSession { get; private set; }

        public static bool SignInGuest(string password)
        {
            if (password == null || password.Length != 32) return false;
            using var sha = System.Security.Cryptography.SHA256.Create();
            var digest = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(password));
            if (BitConverter.ToString(digest).Replace("-", "") != GuestPasswordDigest) return false;
            GuestSession = true;
            _confirmedFree = false;
            Changed?.Invoke();
            return true;
        }
#endif

#if MIRCURIUS_CLOSED_ALPHA
        public static bool Owned => true;
#elif MIRCURIUS_REVIEW_GUEST
        public static bool Owned => GuestSession || StoreOwned;
#else
        public static bool Owned => StoreOwned;
#endif
        // ── пробная партия за видео (бесплатная версия, с 1.3.4) ──
        const string TrialPref = "mircurius.trial";

        /// <summary>За видео открыта одна партия в платном режиме; расходуется, когда такая партия начинается.</summary>
        public static bool TrialPending => !Owned && PlayerPrefs.GetInt(TrialPref, 0) == 1;
        /// <summary>Платные режимы доступны: куплено или есть пробная партия.</summary>
        public static bool Unlocked => Owned || TrialPending;

        public static void GrantTrial()
        {
            PlayerPrefs.SetInt(TrialPref, 1);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        public static void ConsumeTrial()
        {
            PlayerPrefs.SetInt(TrialPref, 0);
            PlayerPrefs.Save();
        }

        /// <summary>Магазин подключён и товар загружен — можно покупать.</summary>
        public static bool Ready => _product != null && _product.availableToPurchase;
        /// <summary>Цена в валюте игрока («299 ₽»); null — магазин ещё не ответил.</summary>
        public static string Price => _product?.metadata?.localizedPriceString;
        public static bool Busy { get; private set; }

        /// <summary>Изменилось состояние: куплено, загружена цена, ошибка.</summary>
        public static event Action Changed;
        /// <summary>Покупка не удалась (текст для игрока уже переведён в интерфейсе по коду).</summary>
        public static event Action<string> Failed;

        static StoreController _store;
        static Product _product;
        static bool _started;

        public static void Init()
        {
#if !MIRCURIUS_CLOSED_ALPHA
            ConnectStore();
#endif
        }

        static async void ConnectStore()
        {
            if (_started) return;
            _started = true;
            MainThread.Ensure();
            try
            {
                _store = UnityIAPServices.StoreController();
                // Все события — до Connect(): незавершённая покупка прошлого запуска может прийти сразу.
                _store.OnPurchasePending += OnPending;
                _store.OnPurchaseConfirmed += OnConfirmed;
                _store.OnPurchaseFailed += f => Fail(f.FailureReason.ToString(), f.Details);
                _store.OnPurchaseDeferred += _ => { Busy = false; Failed?.Invoke("deferred"); Changed?.Invoke(); };
                _store.OnStoreConnected += OnConnected;
                _store.OnStoreDisconnected += d => { _confirmedFree = false; Debug.Log("[Mircurius] Store disconnected: " + d.Message); };
                _store.OnProductsFetched += p => { _product = p.FirstOrDefault(x => x.definition.id == ProductId); _store.FetchPurchases(); Changed?.Invoke(); };
                _store.OnProductsFetchFailed += f => Debug.Log("[Mircurius] Products fetch failed: " + f.FailureReason);
                _store.OnPurchasesFetched += OnPurchasesFetched;
                _store.OnPurchasesFetchFailed += f => Debug.Log("[Mircurius] Purchases fetch failed: " + f.Message);
                await _store.Connect();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Mircurius] IAP init failed: " + e.Message);
            }
        }

        static void OnConnected()
        {
            _store.FetchProducts(new List<ProductDefinition> { new ProductDefinition(ProductId, ProductType.NonConsumable) });
        }

        /// <summary>Сверка с магазином: покупка есть — открыть; магазин ответил, что её нет (возврат) — закрыть.</summary>
        static void OnPurchasesFetched(Orders orders)
        {
            bool has = orders.ConfirmedOrders.Any(Contains) || orders.PendingOrders.Any(Contains);
            if (has != StoreOwned) SetOwned(has);
            _confirmedFree = _product != null && !Owned && !orders.DeferredOrders.Any(Contains);
        }

        static bool Contains(Order o) => o.CartOrdered.Items().Any(i => i.Product?.definition.id == ProductId);

        public static void Buy()
        {
            if (Owned || Busy) return;
            if (!Ready) { Failed?.Invoke("unavailable"); return; }
            Busy = true;
            Changed?.Invoke();
            _store.PurchaseProduct(_product);
        }

        /// <summary>Восстановить покупку (новое устройство): магазин присылает её заново в OnPurchasePending.</summary>
        public static void Restore()
        {
            if (_store == null) { Failed?.Invoke("unavailable"); return; }
            Busy = true;
            Changed?.Invoke();
            _confirmedFree = false;
            _store.RestoreTransactions((ok, error) =>
            {
                Busy = false;
                if (!ok) Failed?.Invoke(error ?? "restore");
                _store.FetchPurchases();
                Changed?.Invoke();
            });
        }

        /// <summary>Сначала выдаём и сохраняем право, потом подтверждаем: неподтверждённая покупка придёт снова.</summary>
        static void OnPending(PendingOrder order)
        {
            if (!Contains(order)) { _store.ConfirmPurchase(order); return; }
            SetOwned(true);                          // повторная выдача безопасна: это флаг, а не валюта
            _store.ConfirmPurchase(order);
        }

        static void OnConfirmed(Order order)
        {
            Busy = false;
            if (order is FailedOrder f) Debug.Log($"[Mircurius] Confirm failed: {f.FailureReason} {f.Details}");
            Changed?.Invoke();
        }

        static void Fail(string reason, string details)
        {
            Busy = false;
            Debug.Log($"[Mircurius] Purchase failed: {reason} {details}");
            // Отмена игроком — не ошибка, сообщение не показываем.
            if (reason != PurchaseFailureReason.UserCancelled.ToString()) Failed?.Invoke(reason);
            Changed?.Invoke();
        }

        static void SetOwned(bool v)
        {
            if (v) _confirmedFree = false;
            PlayerPrefs.SetInt(Pref, v ? 1 : 0);
            PlayerPrefs.Save();
            Busy = false;
            Changed?.Invoke();
        }
    }
}
