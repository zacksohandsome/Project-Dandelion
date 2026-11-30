using UnityEngine;

namespace Dandelion.Expedition
{
    public enum ActorMotion { None, Step, Strike, Hurt, Windup, Recover }

    [RequireComponent(typeof(Animator), typeof(SpriteRenderer))]
    public sealed class ExpeditionActorMotion : MonoBehaviour
    {
        private Animator animator;
        private SpriteRenderer body;

        private void Awake()
        {
            animator = GetComponent<Animator>();
            body = GetComponent<SpriteRenderer>();
        }

        public float Present(ActorMotion motion, Vector2Int direction, bool fast)
        {
            if (motion == ActorMotion.None || !isActiveAndEnabled || animator.runtimeAnimatorController == null)
                return 0f;
            int state = Animator.StringToHash("Base Layer." + motion);
            if (!animator.HasState(0, state))
                return 0f;
            if (direction.x != 0)
                body.flipX = direction.x < 0;
            animator.speed = fast ? 2.6f : 1f;
            animator.Play(state, 0, 0f);
            animator.Update(0f);
            return animator.GetCurrentAnimatorStateInfo(0).length / animator.speed;
        }
    }
}
