using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mircurius.Services
{
    /// <summary>Очередь действий для главного потока Unity (ответы Java/магазина приходят из других потоков).</summary>
    public sealed class MainThread : MonoBehaviour
    {
        static readonly Queue<Action> Queue = new Queue<Action>();
        static MainThread _inst;

        public static void Ensure()
        {
            if (_inst != null) return;
            var go = new GameObject("MainThread");
            DontDestroyOnLoad(go);
            _inst = go.AddComponent<MainThread>();
        }

        public static void Post(Action a)
        {
            lock (Queue) Queue.Enqueue(a);
        }

        void Update()
        {
            while (true)
            {
                Action a;
                lock (Queue) { if (Queue.Count == 0) return; a = Queue.Dequeue(); }
                try { a(); } catch (Exception e) { Debug.LogException(e); }
            }
        }
    }
}
