using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShotField.Core
{
    public enum PropHandoffState { Unheld, HeldByA, Contact, Confirmed, HeldByB }

    [Serializable]
    public struct PropHandoffEvent
    {
        public float time;
        public string propId;
        public string actorA;
        public string actorB;
        public PropHandoffState state;
    }

    /// <summary>道具交接单一所有权状态机：防止双角色同时驱动同一道具或发生瞬移。</summary>
    public sealed class PropHandoffCoordinator : MonoBehaviour
    {
        private readonly Dictionary<string, PropHandoffEvent> _states = new Dictionary<string, PropHandoffEvent>();
        private Transform _propTransform;
        private Transform _socketA;
        private Transform _socketB;

        public PropHandoffState CurrentState { get; private set; } = PropHandoffState.Unheld;
        public string ActiveOwnerActorId { get; private set; } = "";

        public void Bind(string propId, Transform prop, string actorAId, Transform handA, string actorBId, Transform handB)
        {
            _propTransform = prop;
            _socketA = handA;
            _socketB = handB;
            if (!_states.ContainsKey(propId))
                _states[propId] = new PropHandoffEvent
                {
                    time = 0f, propId = propId, actorA = actorAId, actorB = actorBId, state = PropHandoffState.HeldByA
                };
            ApplyState(propId, _states[propId].state, 0f);
        }

        public bool AdvanceHandoff(string propId, float time)
        {
            if (!_states.TryGetValue(propId, out var evt)) return false;
            var next = evt.state switch
            {
                PropHandoffState.HeldByA => PropHandoffState.Contact,
                PropHandoffState.Contact => PropHandoffState.Confirmed,
                PropHandoffState.Confirmed => PropHandoffState.HeldByB,
                _ => evt.state
            };
            if (next == evt.state) return false;
            ApplyState(propId, next, time);
            return true;
        }

        public void ApplyState(string propId, PropHandoffState state, float time)
        {
            if (!_states.TryGetValue(propId, out var evt)) return;
            evt.state = state;
            evt.time = time;
            _states[propId] = evt;
            CurrentState = state;
            ActiveOwnerActorId = state == PropHandoffState.HeldByB ? evt.actorB : (state == PropHandoffState.Unheld ? "" : evt.actorA);

            if (_propTransform == null) return;
            var rb = _propTransform.GetComponent<Rigidbody>();
            if (rb != null && state != PropHandoffState.Unheld) rb.isKinematic = true;

            Transform targetSocket = state == PropHandoffState.HeldByB ? _socketB : _socketA;
            if (targetSocket != null && state != PropHandoffState.Unheld)
                _propTransform.SetPositionAndRotation(targetSocket.position, targetSocket.rotation);
        }

        public bool TryGetEvent(string propId, out PropHandoffEvent evt) => _states.TryGetValue(propId, out evt);
    }
}
