using UnityEngine;

namespace UnityEngine.Delighting
{
    class ProcessOperation : Delighting.IProcessOperation
    {
        public Delighting.ErrorCode error { get; internal set; }
        public Texture2D result { get; internal set; }
    }
}
