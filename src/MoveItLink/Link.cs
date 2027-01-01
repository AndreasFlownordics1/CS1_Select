using System;
using System.Collections.Generic;
using System.Reflection;
using MoveIt;
using MoveItIntegration;

[assembly: AssemblyTitle("CS1_Select, the part for Move It")]
[assembly: AssemblyVersion("0.9.5.0")]

namespace CS1Select.Link
{
    public static class Link
    {
        public static void Connect()
        {
            // Move It asks these when it copies, deletes, brings back or saves something.
            if (!MoveItTool.Integrations.Exists(delegate(MoveItIntegrationBase i) { return i.ID == ColorCopy.Key; })) MoveItTool.Integrations.Add(new ColorCopy());
            MoveItLink.InUse = delegate { return (object)MoveItTool.instance != null && MoveItTool.instance.enabled; };
            MoveItLink.Did = delegate(Step s)
            {
                lock (ActionQueue.instance) ActionQueue.instance.Push(new PaintAction(s));
            };
            MoveItLink.Selected = Selected;
        }

        private static List<uint> Selected()
        {
            List<uint> props = new List<uint>();
            try { foreach (Instance i in MoveIt.Action.selection) if (i.id.Type == InstanceType.Prop && i.isValid) props.Add(i.id.Prop); }
            // Move It changes the selection in the simulation. Then the next picture gets it.
            catch (InvalidOperationException) { return null; }
            return props;
        }
    }

    /// <summary>A change of colors in the history of Move It.</summary>
    public class PaintAction : MoveIt.Action
    {
        private readonly Step _step;
        public PaintAction(Step step) { _step = step; }
        public override void Do() { _step.Do(); Colors.Redraw(_step.Ids); }
        public override void Undo() { _step.Undo(); Colors.Redraw(_step.Ids); }

        public override void ReplaceInstances(Dictionary<Instance, Instance> now)
        {
            foreach (KeyValuePair<Instance, Instance> p in now) if (p.Key.id.Type == InstanceType.Prop) _step.Replace(p.Key.id.Prop, p.Value.id.Prop);
        }
    }

    /// <summary>Lets the color follow when Move It copies a prop, brings a deleted one back, or saves it in a file.</summary>
    public class ColorCopy : MoveItIntegrationBase
    {
        public const string Key = "CS1_Select.Colors";
        public override string ID { get { return Key; } }
        public override Version DataVersion { get { return new Version(1, 0); } }

        public override object Copy(InstanceID from)
        {
            int c = from.Type == InstanceType.Prop && Colors.On ? Colors.Store[from.Prop] : Shade.None;
            return c < 0 ? null : (object)c;
        }

        public override void Paste(InstanceID to, object record, Dictionary<InstanceID, InstanceID> map)
        {
            if (!(record is int) || to.Type != InstanceType.Prop || !Colors.On) return;
            Colors.Store[to.Prop] = (int)record;
            Colors.Redraw(new uint[] { to.Prop });
        }

        public override string Encode64(object record) { return record is int ? Shade.Write((int)record) : null; }

        public override object Decode64(string text, Version version)
        {
            int c = Shade.Read(text);
            return c < 0 ? null : (object)c;
        }
    }
}
