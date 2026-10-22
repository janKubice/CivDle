#nullable enable
using System;
using UnityEngine;

namespace CivDle.App
{
    /// <summary>Volá <see cref="Tick"/> každý snímek — pro služby UI, které se posouvají po snímcích.</summary>
    public sealed class FramePump : MonoBehaviour
    {
        public event Action? Tick;

        private void Update() => Tick?.Invoke();
    }
}
