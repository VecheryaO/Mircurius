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

        public static bool Owned => PlayerPrefs.GetInt(Pref, 0) == 1;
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

        public static async void Init()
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
                _store.OnStoreDisconnected += d => Debug.Log("[Mircurius] Store disconnected: " + d.Message);
                _store.OnProductsFetched += p => { _product = p.FirstOrDefault(x => x.definition.id == ProductId); Changed?.Invoke(); };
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
            _store.FetchPurchases();
        }

        /// <summary>Сверка с магазином: покупка есть — открыть; магазин ответил, что её нет (возврат) — закрыть.</summary>
        static void OnPurchasesFetched(Orders orders)
        {
            bool has = orders.ConfirmedOrders.Any(Contains) || orders.PendingOrders.Any(Contains);
            if (has != Owned) SetOwned(has);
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
            PlayerPrefs.SetInt(Pref, v ? 1 : 0);
            PlayerPrefs.Save();
            Busy = false;
            Changed?.Invoke();
        }
    }
}
