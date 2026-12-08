using System;
using UnityEngine;

namespace ProbablyStolenDoctor.UI
{
    // This filter belongs only to the bedside's silent mono source. Unity applies the normal
    // source volume, mute and master mix; the callback supplies the authored cloth samples.
    internal sealed class ClothFriction : MonoBehaviour
    {
        private sealed class Stroke
        {
            internal readonly float[] Samples;
            internal readonly int Rate;
            internal volatile float Pitch;
            internal Stroke(float[] samples,int rate,float pitch) { Samples=samples; Rate=rate; Pitch=pitch; }
        }

        private float[] _wind, _unwind;
        private int _windRate, _unwindRate;
        private volatile int _outputRate;
        private volatile float _gain = .84f;
        private volatile Stroke _requested;
        private volatile bool _hasMixed;
        internal bool HasMixed => _hasMixed;
        // Only the audio thread changes the currently mixed stroke and its sample position.
        private Stroke _playing;
        private double _position;

        internal void Configure(float[] wind,int windRate,float[] unwind,int unwindRate,int outputRate)
        {
            _wind=wind; _windRate=windRate;
            _unwind=unwind; _unwindRate=unwindRate;
            _outputRate=outputRate;
        }

        internal void SetOutputRate(int rate) { _outputRate=rate; }
        internal void SetGain(float gain) { _gain=gain; }
        internal void Quiet() { _requested=null; }

        internal void Move(bool reverse,float pitch)
        {
            var samples=reverse ? _unwind : _wind;
            var stroke=_requested;
            if (stroke!=null && stroke.Samples==samples) stroke.Pitch=pitch;
            else _requested=new Stroke(samples,reverse ? _unwindRate : _windRate,pitch);
        }

        internal void OnAudioFilterRead(float[] data,int channels)
        {
            if (!_hasMixed) _hasMixed=true;
            var stroke=_requested;
            int rate=_outputRate;
            if (stroke!=_playing) { _playing=stroke; _position=0; }
            if (stroke==null || rate<=0 || channels<=0)
            {
                Array.Clear(data,0,data.Length);
                return;
            }
            var samples=stroke.Samples;
            double step=(double)stroke.Rate*stroke.Pitch/rate;
            float gain=_gain;
            for (int i=0;i<data.Length;)
            {
                int first=(int)_position;
                int next=first+1==samples.Length ? 0 : first+1;
                float value=samples[first]+(samples[next]-samples[first])*(float)(_position-first);
                value*=gain;
                for (int channel=0;channel<channels && i<data.Length;channel++) data[i++]=value;
                _position+=step;
                if (_position>=samples.Length) _position%=samples.Length;
            }
        }
    }
}
