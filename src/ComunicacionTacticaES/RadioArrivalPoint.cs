using System;
using Rage;

namespace ComunicacionTacticaES
{
    /// <summary>
    /// Calcula donde debe aparecer una unidad de apoyo para que no lo haga
    /// encima del agente que la pide (el fallo que se veia en persecuciones).
    /// La llegada se coloca detras del vehiculo o del agente, a 70-130 m, y
    /// siempre sobre una calle transitable; si no hay calle valida a esa
    /// distancia, no se inventa un punto encima del jugador.
    /// </summary>
    internal static class RadioArrivalPoint
    {
        internal const float MinDistance = 40f;
        internal const float MaxDistance = 220f;

        private static readonly float[] BehindDistances = new float[] { 70f, 95f, 130f };
        private static readonly float[] SideOffsets = new float[] { 45f, -45f };

        /// <summary>
        /// (0,0,0) es el valor que devuelve Main cuando el ped local aun no es valido
        /// (carga, transicion o muerte). No es una posicion de juego utilizable: pedir
        /// una unidad ahi la crearia en mitad del oceano.
        /// </summary>
        internal static bool IsUsableOrigin(Vector3 origin)
        {
            if (float.IsNaN(origin.X) || float.IsNaN(origin.Y) || float.IsNaN(origin.Z)) return false;
            if (float.IsInfinity(origin.X) || float.IsInfinity(origin.Y) || float.IsInfinity(origin.Z)) return false;
            return origin.X != 0f || origin.Y != 0f || origin.Z != 0f;
        }

        /// <summary>
        /// Devuelve un punto de llegada valido para una unidad de apoyo.
        /// heading usa la convencion de GTA (0 = norte, 90 = oeste).
        /// </summary>
        internal static bool TryCompute(Vector3 origin, float heading, Func<Vector3, Vector3> streetLookup, out Vector3 arrival)
        {
            arrival = origin;

            float h = heading;
            if (float.IsNaN(h) || float.IsInfinity(h)) h = 0f;
            while (h < 0f) h += 360f;
            while (h >= 360f) h -= 360f;

            double rad = h * Math.PI / 180.0;
            float forwardX = (float)-Math.Sin(rad);
            float forwardY = (float)Math.Cos(rad);

            // Primero por detras: la unidad entra por la espalda y no se materializa delante.
            for (int i = 0; i < BehindDistances.Length; i++)
            {
                float distance = BehindDistances[i];
                if (TryCandidate(origin, streetLookup,
                    origin.X - forwardX * distance,
                    origin.Y - forwardY * distance,
                    out arrival))
                {
                    return true;
                }
            }

            // Si la calle de atras no existe, se prueba el flanco trasero.
            for (int i = 0; i < SideOffsets.Length; i++)
            {
                float side = SideOffsets[i];
                float back = 55f;
                if (TryCandidate(origin, streetLookup,
                    origin.X - forwardX * back + forwardY * side,
                    origin.Y - forwardY * back - forwardX * side,
                    out arrival))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryCandidate(Vector3 origin, Func<Vector3, Vector3> streetLookup, float x, float y, out Vector3 arrival)
        {
            arrival = origin;
            Vector3 candidate = new Vector3(x, y, origin.Z);

            if (streetLookup != null)
            {
                bool snapped = false;
                Vector3 street = candidate;
                try
                {
                    street = streetLookup(candidate);
                    snapped = true;
                }
                catch
                {
                    snapped = false;
                }

                if (snapped)
                {
                    // Si la calle mas cercana queda pegada al agente, el punto no sirve.
                    if (!IsUsable(origin, street)) return false;
                    arrival = street;
                    return true;
                }
            }

            if (IsUsable(origin, candidate))
            {
                arrival = candidate;
                return true;
            }
            return false;
        }

        private static bool IsUsable(Vector3 origin, Vector3 candidate)
        {
            if (float.IsNaN(candidate.X) || float.IsNaN(candidate.Y) || float.IsNaN(candidate.Z)) return false;
            if (float.IsInfinity(candidate.X) || float.IsInfinity(candidate.Y) || float.IsInfinity(candidate.Z)) return false;
            float distance = Vector3.Distance(origin, candidate);
            return distance >= MinDistance && distance <= MaxDistance;
        }
    }
}
