#if FOOTBALL_READY
using System.Linq;
using UnityEngine;

namespace FootballSim.Unity
{
    public sealed class Athlete : MonoBehaviour
    {
        public Transform marker;
        Transform[] bones;
        Quaternion[] bind;
        float stride;
        void Awake()
        {
            var all = GetComponentsInChildren<Transform>(true);
            string[] names =
            {
                "ThighL",
                "ThighR",
                "ShinL",
                "ShinR",
                "ArmL",
                "ArmR",
                "Spine",
                "ForearmL",
                "ForearmR"
            };
            bones = names.Select(n => all.FirstOrDefault(b => b.name == n)).ToArray();
            bind = bones.Select(b => b ? b.localRotation : Quaternion.identity).ToArray();
        }

        public void Kit(Color color)
        {
            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>())
                foreach (var material in r.materials)
                    if (material.name.StartsWith("Shirt"))
                        material.color = color;
        }

        void Pose(int i, float x, float z = 0)
        {
            if (bones[i])
                bones[i].localRotation = bind[i] * Quaternion.Euler(x, 0, z);
        }

        public void Render(Player p, int tick, bool selected)
        {
            marker.gameObject.SetActive(selected);
            transform.position = new Vector3(p.P.X, 0, p.P.Y);
            transform.rotation = Quaternion.LookRotation(new Vector3(p.Face.X, 0, p.Face.Y));
            float v = p.Velocity.Length();
            stride += Time.deltaTime * v * 2.35f;
            float swing = Mathf.Sin(stride) * Mathf.Min(40, 7 * v);
            float impact = Mathf.Clamp01(1 - (tick - p.LastAction) / 42f);
            float kick = p.Contact == Touch.Laces || p.Contact == Touch.Instep || p.Contact == Touch.Tackle ? impact : 0;
            float spread = p.Rushing ? 55 : p.Contact == Touch.Save ? impact * 85 : 0;
            Pose(0, swing);
            Pose(1, -swing - 64 * kick);
            Pose(2, Mathf.Max(0, -swing));
            Pose(3, Mathf.Max(0, swing) + 22 * kick);
            Pose(4, -swing * .72f, -12 - spread);
            Pose(5, swing * .72f, 12 + spread);
            Pose(7, -24 - v * 4);
            Pose(8, -24 - v * 4);
            Pose(6, 4 + v + (p.Contact == Touch.Header ? impact * 18 : 0), p.Lean.Y * 28);
        }
    }
}
#endif
