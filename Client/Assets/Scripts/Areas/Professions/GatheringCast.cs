using Assets.Scripts.Areas.Character.Enums;
using Assets.Scripts.Areas.Character.Models;
using Assets.Scripts.Areas.Inventory.Enums;
using Unity.Netcode;
using UnityEngine;

namespace Assets.Scripts.Areas.Professions
{
    // Server-owned, single-use timing claim. No target means no accepted begin.
    public sealed class GatheringCast
    {
        private NetworkObject _target;
        private ulong _targetId;
        private InventoryItemEnum _tool;
        private Vector3 _position;
        private double _readyAt;
        private double _expiresAt;

        public bool Active => _target != null;

        public float Begin(NetworkObject target, Transform player, CharacterDto character, ExperienceTypeEnum profession, float baseDuration, out int stat)
        {
            _target = target;
            _targetId = target.NetworkObjectId;
            _tool = GatheringTools.GetTool(character, profession);
            _position = player.position;
            stat = GatheringTools.GetStat(character, profession);
            var duration = GatheringTools.Duration(baseDuration, stat);

            _readyAt = Time.timeAsDouble + duration;
            _expiresAt = _readyAt + 3d;

            return duration;
        }

        public bool IsValid(Transform player, CharacterDto character, ExperienceTypeEnum profession, float maxDistance)
        {
            return _target != null && _target.IsSpawned && _target.NetworkObjectId == _targetId
                && _target.gameObject.activeInHierarchy
                && Time.timeAsDouble <= _expiresAt
                && Vector3.Distance(_position, player.position) <= 0.15f
                && Vector3.Distance(player.position, _target.transform.position) <= maxDistance
                && GatheringTools.GetTool(character, profession) == _tool
                && GatheringTools.Matches(_tool, profession);
        }

        public bool Complete(NetworkObject target, Transform player, CharacterDto character, ExperienceTypeEnum profession, float maxDistance)
        {
            var accepted = target == _target && IsValid(player, character, profession, maxDistance)
                && Time.timeAsDouble >= _readyAt;

            Cancel();

            return accepted;
        }

        public void Cancel()
        {
            _target = null;
        }
    }
}
