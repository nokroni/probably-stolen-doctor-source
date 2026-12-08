using System;

namespace ProbablyStolenDoctor.Clinic
{
    // Game reserve ranges from 0 to 1. Damage storage makes a default
    // session healthy and keeps each tissue's response independent.
    internal struct OrganCondition
    {
        private double _heartDamage, _liverDamage;
        private double _leftLungDamage, _rightLungDamage, _leftKidneyDamage, _rightKidneyDamage;
        private double _brainOxygenDamage, _brainLocalDamage;

        internal double Heart => 1 - _heartDamage;
        internal double LeftLung => 1 - _leftLungDamage;
        internal double RightLung => 1 - _rightLungDamage;
        internal double Lungs => (LeftLung + RightLung) * .5;
        internal double LeftKidney => 1 - _leftKidneyDamage;
        internal double RightKidney => 1 - _rightKidneyDamage;
        internal double Kidneys => (LeftKidney + RightKidney) * .5;
        internal double Liver => 1 - _liverDamage;
        internal double Brain => (1 - _brainOxygenDamage) * (1 - _brainLocalDamage);

        internal void AdjustHeart(double reserveChange)
        {
            if (!double.IsNaN(reserveChange)) _heartDamage = Unit(_heartDamage - reserveChange);
        }

        internal void InjureLung(bool right, double damage)
        {
            if (right) _rightLungDamage = Unit(_rightLungDamage + damage);
            else _leftLungDamage = Unit(_leftLungDamage + damage);
        }

        // Ongoing loss of filtration cannot heal while acute circulation is restored.
        private double _kidneyDamageFloor;

        internal void SetChronicKidneyReserve(double reserve)
        {
            _kidneyDamageFloor = 1 - Unit(reserve);
            _leftKidneyDamage = Math.Max(_leftKidneyDamage,_kidneyDamageFloor);
            _rightKidneyDamage = Math.Max(_rightKidneyDamage,_kidneyDamageFloor);
        }

        internal void Advance(double seconds, double perfusion, double oxygenation,
            double heartInsult, double lungInsult, double kidneyInsult, double liverInsult, double brainDeficitSeconds,
            double brainInsult = 0, double leftLungInsult = 0, double rightLungInsult = 0,
            double leftKidneyInsult = 0, double rightKidneyInsult = 0)
        {
            _brainOxygenDamage = Unit(brainDeficitSeconds / BrainOxygenDeficit.TerminalFloor);
            if (seconds <= 0 || double.IsNaN(seconds) || double.IsInfinity(seconds)) return;

            double flow = Unit(perfusion), oxygen = Unit(oxygenation);
            double delivery = flow * oxygen;
            double lowFlow = 1 - flow, lowOxygen = 1 - oxygen;

            // Heart reserve responds to delivery and local ischemia. Lung
            // injury is driven mostly by the condition affecting the chest.
            double severeDeliveryGap = Math.Max(0,1 - delivery / .55);
            _heartDamage = Evolve(_heartDamage, seconds, .008 * severeDeliveryGap, heartInsult, .014, .0095 * delivery);
            double lungStress = .0025 * lowFlow + .0015 * lowOxygen;
            _leftLungDamage = Evolve(_leftLungDamage, seconds, lungStress, lungInsult + leftLungInsult, .014, .004 * delivery);
            _rightLungDamage = Evolve(_rightLungDamage, seconds, lungStress, lungInsult + rightLungInsult, .014, .004 * delivery);
            double kidneyStress = .0075 * lowFlow + .001 * lowOxygen;
            _leftKidneyDamage = Math.Max(_kidneyDamageFloor, Evolve(_leftKidneyDamage, seconds, kidneyStress,
                kidneyInsult + leftKidneyInsult, .009, .0028 * delivery));
            _rightKidneyDamage = Math.Max(_kidneyDamageFloor, Evolve(_rightKidneyDamage, seconds, kidneyStress,
                kidneyInsult + rightKidneyInsult, .009, .0028 * delivery));
            _liverDamage = Evolve(_liverDamage, seconds, .004 * lowFlow + .002 * lowOxygen, liverInsult, .007, .002 * delivery);
            _brainLocalDamage = Evolve(_brainLocalDamage, seconds, 0, brainInsult, .014, .003 * delivery);
        }

        private static double Evolve(double current, double seconds, double systemicStress,
            double localInsult, double localRate, double recovery)
        {
            double localStress = Unit(localInsult);
            return Unit(current + seconds * (systemicStress + localRate * localStress - recovery * (1 - localStress)));
        }

        private static double Unit(double value) => double.IsNaN(value) ? 0 : Math.Max(0, Math.Min(1, value));
    }
}
