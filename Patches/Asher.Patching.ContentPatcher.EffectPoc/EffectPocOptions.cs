using System;
using Asher.ContentPatcher.EffectPoc;

namespace Asher.Patching.ContentPatcher.EffectPoc
{
    internal sealed class EffectPocOptions
    {
        public EffectPocOptions(EffectReplacementPlan plan, Action<string> info, Action<string> warning)
        {
            Plan = plan ?? throw new ArgumentNullException(nameof(plan));
            Info = info ?? throw new ArgumentNullException(nameof(info));
            Warning = warning ?? throw new ArgumentNullException(nameof(warning));
        }

        public EffectReplacementPlan Plan { get; }
        public Action<string> Info { get; }
        public Action<string> Warning { get; }
    }
}
