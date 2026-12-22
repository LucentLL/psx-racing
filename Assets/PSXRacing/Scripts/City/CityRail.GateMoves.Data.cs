namespace PSXRacing.City
{
    /// <summary>(MEDIANS-1222) Made by CityRefSpots.RunGateCensus: do not edit. One row a gate the tiles baked before PSX_CITY_RXRCLEAR
    /// hold at a wrong place: old x, z; new x, z (NaN: a second set between two tracks of one crossing, taken out); height change; turn (rad).</summary>
    public static class CityRailGateMoves
    {
        public static readonly float[] D =
        {
            -15514.1f, 22537.23f, -15514.04f, 22538.09f, 0.013f, 0f,   // Killian Road, too near
            -15523.6f, 22530.46f, -15523.67f, 22529.6f, -0.015f, 0f,   // Killian Road, too near
            -17749.3f, 11838.93f, -17745.88f, 11839.1f, 0.044f, 0f,   // Highland Street, in the road
            -15163.44f, 5357.907f, -15163.51f, 5357.013f, -0.006f, 0f,   // Old Dowd Road, too near
            -15153.89f, 5364.125f, -15153.81f, 5365.02f, 0.017f, 0f,   // Old Dowd Road, too near
            -14685.31f, -5924.854f, -14684.52f, -5924.947f, -0f, 0f,   // Steele Creek Road, too near
            -14693.83f, -5914.806f, -14694.62f, -5914.713f, 0f, 0f,   // Steele Creek Road, too near
            -10213.8f, -7446.699f, -10212.06f, -7443.327f, -0.127f, 0f,   // Westinghouse Boulevard, in the road
            -10231.81f, -7462.125f, -10236.36f, -7471.026f, -0.197f, 0f,   // Westinghouse Boulevard, in the road
            17635.78f, 4265.061f, 17636.71f, 4265.292f, 0.003f, 0f,   // Cabarrus Road, too near
            749.491f, 10167.44f, 763.239f, 10188.37f, 0.233f, 0f,   // Jeff Adams Drive, in the road
            277.076f, 9410.709f, 277.781f, 9412.138f, -0.007f, 0f,   // Starita Road, in the road
            -6472.798f, 8688.076f, -6473.745f, 8689.728f, 0.011f, 0f,   // South Hoskins Road, in the road
            -5184.993f, 743.692f, -5180.609f, 753.343f, -0.029f, 0f,   // Whitton Street, in the road
            -5424.842f, -2128.351f, -5424.994f, -2126.276f, -0.003f, 0f,   // Tyvola Road, in the road
            -5432.225f, -2151.478f, -5432.081f, -2153.537f, -0.009f, 0f,   // Tyvola Road, in the road
            -5556.558f, -6615.761f, -5555.782f, -6614.034f, -0.002f, 0f,   // East Hebron Street, in the road
            -5363.939f, -5219.712f, -5363.726f, -5220.544f, 0.007f, 0f,   // (ramp), too near
            -5359.94f, -5195.048f, -5360.009f, -5194.661f, 0f, 0f,   // East Arrowood Road, too near
            9622.521f, 14017.21f, 9623.275f, 14017.53f, -0.001f, 0f,   // Back Creek Church Road, too near
            -14580.26f, 5079.122f, -14581.12f, 5078.968f, -0.02f, 0.0459f,   // Old Dowd Road, too near
            554.381f, 7406.359f, 556.99f, 7402.53f, -0.005f, 0f,   // North Tryon Street, in the road
            550.388f, 7427.769f, 548.004f, 7431.251f, 0.002f, 0f,   // North Tryon Street, in the road
            -195.174f, 8447.866f, -196.57f, 8442.57f, -0.041f, 0f,   // North Graham Street, in the road
            -878.258f, 5656.888f, float.NaN, float.NaN, 0f, 0f,   // East 16th Street, second set
            -11088.68f, 10238f, -11087.72f, 10237.62f, -0.012f, 0f,   // Old Mount Holly Road, too near
            -11091.08f, 10248.55f, -11092.05f, 10248.92f, -0f, 0f,   // Old Mount Holly Road, too near
            -2052.105f, 25973.45f, -2052.111f, 25972.65f, 0f, 0f,   // Fourth Street, too near
            -2043.158f, 25982.89f, -2043.169f, 25983.69f, 0f, 0f,   // Fourth Street, too near
            -2103.527f, 25173.57f, -2103.16f, 25174.91f, 0.003f, -0.046f,   // Huntersville-Concord Road, in the road
            -1818.148f, 23789.46f, -1820.01f, 23794f, -0.081f, 0f,   // Holbrooks Road, in the road
            -1822.808f, 23777.14f, -1822.506f, 23776.4f, -0.009f, 0f,   // Holbrooks Road, too near
            -104.474f, 20007.55f, -104.64f, 20008.44f, 0.011f, 0f,   // Independence Hill Road, too near
            -110.089f, 19989.23f, -109.913f, 19988.35f, 0.01f, 0f,   // Independence Hill Road, too near
            -388.412f, 18776.52f, -388.629f, 18775.75f, -0.002f, 0f,   // Hucks Road, too near
            -376.65f, 18785.11f, -376.433f, 18785.87f, -0.005f, 0f,   // Hucks Road, too near
            1114.969f, 12952.81f, 1117.488f, 12951.83f, -0.014f, 0.0065f,   // Nevin Road, in the road
            914.94f, 10424.72f, float.NaN, float.NaN, 0f, 0f,   // Trailer Drive, second set
            898.023f, 10415.24f, 897.818f, 10414.85f, -0.023f, 0f,   // Trailer Drive, too near
            -591.882f, 17211.06f, -593.814f, 17212.57f, 0.023f, 0f,   // Old Statesville Road, in the road
            -9950.921f, -7614.177f, -9951.771f, -7615.836f, -0.001f, 0f,   // Westinghouse Boulevard, in the road
            11884.42f, 3395.267f, 11886.25f, 3394.72f, 0.006f, 0f,   // Harrisburg Road, in the road
            17398.94f, -15537.1f, 17398.34f, -15536.55f, -0.009f, 0f,   // Hayes Road, too near
            17401.69f, -15552.09f, 17402.27f, -15552.65f, -0.013f, 0f,   // Hayes Road, too near
            17051.82f, -15199.13f, 17051.18f, -15198.66f, 0.002f, 0f,   // Hayes Road, too near
            17052.41f, -15212.13f, 17052.9f, -15212.76f, -0.045f, 0f,   // Hayes Road, too near
            11228.12f, -9577.74f, 11227.48f, -9577.145f, -0.024f, 0f,   // Campus Ridge Road, too near
            11233.04f, -9595.023f, 11233.61f, -9595.75f, 0.031f, -0.0197f,   // Campus Ridge Road, too near
            9860.741f, -8338.487f, 9859.718f, -8337.812f, 0.018f, 0.033f,   // Tank Town Road, too near
            9496.485f, -8066.068f, 9497.738f, -8067.052f, -0.001f, 0f,   // Crestdale Road, too near
            9493.856f, -8052.592f, 9493.232f, -8052.103f, -0.026f, 0f,   // Crestdale Road, too near
            8773.731f, -7502.335f, 8775.779f, -7503.925f, 0.117f, 0f,   // North Trade Street, in the road
            -1520.874f, 22868.51f, -1519.922f, 22866.65f, -0.003f, 0f,   // Meacham Farm Drive, too near
            -1535.375f, 22916.69f, -1536.704f, 22923.04f, 0.113f, 0f,   // Meacham Farm Drive, too near
            -13797.62f, 11799.88f, -13796.9f, 11799.44f, 0.005f, 0f,   // Rhyne Road, too near
            -13803.92f, 11815.41f, -13806.76f, 11817.77f, -0.003f, 0f,   // Rhyne Road, too near
            -13805.52f, 11765.34f, -13804.83f, 11764.84f, 0.021f, 0f,   // Rhyne Road, too near
            -13812.47f, 11781.35f, -13813.17f, 11781.85f, -0.022f, 0f,   // Rhyne Road, too near
            238.854f, 3453.65f, 238.769f, 3454.041f, 0.004f, 0f,   // Pecan Avenue, too near
            17165.65f, 4198.052f, 17166.45f, 4198.071f, 0.006f, 0f,   // Blair Road, too near
            17155.15f, 4206.834f, 17154.35f, 4206.824f, 0f, 0f,   // Blair Road, too near
            -10997.77f, 10669.22f, -10999.21f, 10670.53f, -0.013f, 0.0182f,   // Mount Holly Road, too near
            -11012.18f, 10662.77f, float.NaN, float.NaN, 0f, 0f,   // Mount Holly Road, second set
            -266.407f, 8346.509f, -262.411f, 8348.938f, -0.008f, -0.0103f,   // North Graham Street, in the road
            -15373.19f, 19084.06f, -15369.09f, 19085.24f, 0.07f, 0f,   // Lucia Riverbend Highway, in the road
            -18058.5f, 12580.6f, float.NaN, float.NaN, 0f, 0f,   // North Main Street, second set
            -7960.249f, -8191.104f, -7961.069f, -8190.139f, -0.091f, 0f,   // East Westinghouse Boulevard, too near
            -7956.318f, -8209.613f, -7955.498f, -8210.579f, -0.068f, 0f,   // East Westinghouse Boulevard, too near
            -8410.329f, -7677.148f, -8409.815f, -7677.753f, -0.021f, 0f,   // Nations Ford Road, too near
            -7129.257f, 10136.98f, -7127.898f, 10135.53f, -0.003f, 0f,   // Hovis Road, in the road
            -5201.12f, 740.077f, -5205.388f, 730.593f, 0.086f, 0f,   // Whitton Street, in the road
            -3737.844f, 3104.052f, -3740.01f, 3100.813f, 0.005f, 0f,   // West Boulevard, in the road
            -1902.515f, 4710.346f, -1901.09f, 4711.554f, -0.001f, 0f,   // East 6th Street, in the road
            4410.591f, 9052.856f, 4407.543f, 9046.653f, -0.06f, 0f,   // Orr Road, in the road
            4426.621f, 9055.513f, 4431.185f, 9065.001f, 0.119f, 0f,   // Orr Road, in the road
            4676.413f, 10310.77f, 4676.661f, 10312.55f, -0.007f, 0f,   // Tom Hunter Road, too near
            5108.348f, 11303.9f, 5107.602f, 11303.06f, -0.019f, 0f,   // Periwinkle Hill Avenue, too near
            6558.37f, 13964.73f, 6559.645f, 13966.27f, -0.01f, 0f,   // J W Clay Boulevard, in the road
            6530.646f, 13959.23f, 6529.343f, 13957.71f, 0.008f, 0f,   // J W Clay Boulevard, in the road
            -15962.05f, 26163.21f, -15962.36f, 26163.98f, -0.01f, 0f,   // Sifford Road, too near
            -15967.21f, 26152.3f, -15966.88f, 26151.54f, 0.01f, 0f,   // Sifford Road, too near
            5131.938f, 11304.46f, 5132.483f, 11305.07f, 0.011f, 0f,   // Periwinkle Hill Avenue, too near
            -6051.121f, 8980.669f, -6050.35f, 8979.58f, -0.039f, 0f,   // South Hoskins Road, in the road
            -6384.312f, 9513.473f, -6385.711f, 9518.682f, 0.066f, 0f,   // Rozzelles Ferry Road, in the road
            -6144.501f, 9803.45f, -6145.94f, 9802.454f, 0.015f, 0f,   // Brookshire Boulevard, too near
            -5022.032f, 10094.87f, -5020.405f, 10093.9f, 0.007f, 0f,   // North Hoskins Road, in the road
            9603.613f, 14024.74f, 9602.868f, 14024.39f, 0.008f, 0f,   // Back Creek Church Road, too near
            8195.271f, 11911.58f, 8195.522f, 11912.35f, 0.005f, 0f,   // McLean Road, too near
            8177.809f, 11902.88f, 8177.537f, 11902.12f, -0f, 0f,   // McLean Road, too near
            -2022.62f, 4625.418f, -2025.486f, 4622.987f, 0.038f, 0f,   // East 5th Street, in the road
            -14556.92f, 5058.091f, -14555.92f, 5057.904f, 0.001f, 0f,   // Old Dowd Road, too near
            -5042.781f, 1082.323f, -5043.186f, 1081.526f, -0.002f, 0f,   // Clanton Road, too near
            -182.738f, 8504.519f, -180.676f, 8507.513f, 0.047f, 0f,   // Atando Avenue, in the road
            -200.36f, 8494.936f, -201.879f, 8492.782f, -0.09f, 0f,   // Atando Avenue, in the road
            -10088.33f, -7554.297f, -10087.71f, -7554.75f, -0.001f, 0f,   // Granite Street, too near
        };
        /// <summary>One row a stop line or RXR marking: its middle x, z, heading (rad), half size across and along; the new middle (NaN: taken out),
        /// heading, scale across, height change, 0.</summary>
        public static readonly float[] M =
        {
            -17752.52f, 11851.81f, -2.5734f, 2.593f, 0.3f, -17750.18f, 11852.07f, -2.5734f, 1f, 0.009f, 0f,   // Highland Street stop line
            -17737.01f, 11877.24f, -2.669f, 1.147f, 4.2f, -17734.71f, 11877.72f, -2.669f, 1f, 0.021f, 0f,   // Highland Street RXR
            -17739.59f, 11878.55f, -2.669f, 1.147f, 4.2f, -17737.29f, 11879.03f, -2.669f, 1f, 0.021f, 0f,   // Highland Street RXR
            -17757.9f, 11834.5f, 0.6737f, 2.593f, 0.3f, -17755.51f, 11834.57f, 0.659f, 1f, 0.018f, 0f,   // Highland Street stop line
            -17779.28f, 11813.06f, 0.7959f, 1.147f, 4.2f, -17776.95f, 11812.78f, 0.7959f, 1f, 0.022f, 0f,   // Highland Street RXR
            -17777.25f, 11810.99f, 0.7959f, 1.147f, 4.2f, -17774.92f, 11810.71f, 0.7959f, 1f, 0.022f, 0f,   // Highland Street RXR
            -10214.05f, -7452.431f, -1.0948f, 3.658f, 0.3f, -10212.41f, -7449.248f, -1.0948f, 1f, -0f, 0f,   // Westinghouse Boulevard stop line
            -10188.29f, -7467.936f, -1.0948f, 1.5f, 4.2f, -10187.48f, -7466.369f, -1.0948f, 1f, -0f, 0f,   // Westinghouse Boulevard RXR
            -10186.47f, -7464.418f, -1.0948f, 1.5f, 4.2f, -10185.67f, -7462.852f, -1.0948f, 1f, -0f, 0f,   // Westinghouse Boulevard RXR
            -10231.62f, -7456.325f, 2.0609f, 3.658f, 0.3f, -10233.79f, -7460.568f, 2.0609f, 1f, 0f, 0f,   // Westinghouse Boulevard stop line
            -10256.76f, -7440.295f, 2.1938f, 1.5f, 4.2f, -10259.83f, -7444.712f, 2.1938f, 1f, 0f, 0f,   // Westinghouse Boulevard RXR
            -10259.06f, -7443.509f, 2.1938f, 1.5f, 4.2f, -10262.14f, -7447.926f, 2.1938f, 1f, 0f, 0f,   // Westinghouse Boulevard RXR
            -6469.082f, 8686.795f, -2.2028f, 1.679f, 0.3f, -6469.998f, 8688.392f, -2.2028f, 1f, 0.01f, 0f,   // South Hoskins Road stop line
            -6444.988f, 8704.647f, -2.209f, 1.5f, 4.2f, -6445.913f, 8706.239f, -2.209f, 1f, 0.009f, 0f,   // South Hoskins Road RXR
            -6478.734f, 8675.043f, 0.9634f, 1.679f, 0.3f, -6479.61f, 8676.661f, 0.9634f, 1f, 0.011f, 0f,   // South Hoskins Road stop line
            -6503.935f, 8658.584f, 1.0159f, 1.5f, 4.2f, -6504.725f, 8660.245f, 1.0159f, 1f, 0.007f, 0f,   // South Hoskins Road RXR
            -5330.576f, 424.349f, -2.5855f, 1.829f, 0.3f, -5332.928f, 415.519f, -2.3666f, 1f, 0.021f, 0f,   // Old Pineville Road stop line
            -5317.276f, 451.23f, -2.6984f, 1.5f, 4.2f, -5317.411f, 442.419f, -2.6981f, 1f, -0.092f, 0f,   // Old Pineville Road RXR
            -5420.401f, -2135.609f, -1.2077f, 3.658f, 0.3f, -5420.533f, -2133.603f, -1.2077f, 1f, -0.009f, 0f,   // Tyvola Road stop line
            -5585.307f, -6610.969f, 1.9915f, 1.679f, 0.3f, -5584.559f, -6609.3f, 1.9915f, 1f, -0f, 0f,   // East Hebron Street stop line
            -5612.683f, -6598.674f, 1.9968f, 1.5f, 4.2f, -5611.927f, -6597.009f, 1.9968f, 1f, 0f, 0f,   // East Hebron Street RXR
            548.822f, 7409.395f, 1.1054f, 3.658f, 0.3f, 551.445f, 7405.453f, 1.1054f, 1f, -0.001f, 0f,   // North Tryon Street stop line
            555.856f, 7424.767f, -2.0565f, 3.658f, 0.3f, 553.572f, 7428.015f, -2.0565f, 1f, 0.002f, 0f,   // North Tryon Street stop line
            583.311f, 7437.021f, -2.0565f, 1.5f, 4.2f, 582.041f, 7438.347f, -2.0565f, 1f, 0.006f, 0f,   // North Tryon Street RXR
            581.464f, 7440.521f, -2.0565f, 1.5f, 4.2f, 580.194f, 7441.847f, -2.0565f, 1f, 0.006f, 0f,   // North Tryon Street RXR
            -201.601f, 8449.109f, 0.6132f, 4.422f, 0.3f, -202.94f, 8444.028f, 0.6132f, 1f, 0f, 0f,   // North Graham Street stop line
            -878.719f, 5652.965f, -0.8399f, 1.679f, 0.3f, float.NaN, 0f, 0f, 1f, 0f, 0f,   // East 16th Street
            -2100.666f, 25168.6f, -1.6581f, 3.658f, 0.3f, -2100.468f, 25169.75f, -1.6581f, 1f, -0.003f, 0f,   // Huntersville-Concord Road stop line
            -2070.612f, 25169.02f, -1.6464f, 1.5f, 4.2f, -2070.315f, 25169.04f, -1.6464f, 1f, -0.005f, 0f,   // Huntersville-Concord Road RXR
            -2070.911f, 25172.96f, -1.6464f, 1.5f, 4.2f, -2070.614f, 25172.98f, -1.6464f, 1f, -0.005f, 0f,   // Huntersville-Concord Road RXR
            1121.836f, 12963.63f, -1.981f, 1.679f, 0.3f, 1124.237f, 12962.68f, -1.981f, 1f, -0.03f, 0f,   // Nevin Road stop line
            1149.347f, 12975.59f, -1.981f, 1.5f, 4.2f, 1151.748f, 12974.64f, -1.981f, 1f, -0.056f, 0f,   // Nevin Road RXR
            1106.088f, 12952.53f, 1.1671f, 1.679f, 0.3f, 1108.482f, 12951.56f, 1.1671f, 1f, -0.002f, 0f,   // Nevin Road stop line
            1078.499f, 12940.75f, 1.1671f, 1.5f, 4.2f, 1080.894f, 12939.78f, 1.1671f, 1f, 0.006f, 0f,   // Nevin Road RXR
            -588.702f, 17212.97f, 3.1159f, 1.679f, 0.3f, -590.569f, 17214.44f, 3.1159f, 1f, 0.009f, 0f,   // Old Statesville Road stop line
            -590.608f, 17242.76f, 3.0412f, 1.5f, 4.2f, -592.579f, 17244.08f, 3.0412f, 1f, -0.003f, 0f,   // Old Statesville Road RXR
            -584.767f, 17189.05f, 0.0315f, 1.679f, 0.3f, -586.547f, 17190.62f, 0.0315f, 1f, 0.018f, 0f,   // Old Statesville Road stop line
            -9930.518f, -7599.297f, -1.0887f, 5.486f, 0.3f, -9931.352f, -7600.925f, -1.0887f, 1f, -0f, 0f,   // Westinghouse Boulevard stop line
            -9905.758f, -7616.671f, -1.0872f, 1.5f, 4.2f, -9906.593f, -7618.298f, -1.0872f, 1f, -0f, 0f,   // Westinghouse Boulevard RXR
            -9903.964f, -7613.256f, -1.0872f, 1.5f, 4.2f, -9904.8f, -7614.883f, -1.0872f, 1f, -0f, 0f,   // Westinghouse Boulevard RXR
            -9902.17f, -7609.841f, -1.0872f, 1.5f, 4.2f, -9903.006f, -7611.468f, -1.0872f, 1f, -0f, 0f,   // Westinghouse Boulevard RXR
            -9949.926f, -7606.728f, 2.0621f, 5.486f, 0.3f, -9950.756f, -7608.357f, 2.0621f, 1f, -0f, 0f,   // Westinghouse Boulevard stop line
            -9974.575f, -7589.198f, 2.061f, 1.5f, 4.2f, -9975.404f, -7590.828f, 2.061f, 1f, -0f, 0f,   // Westinghouse Boulevard RXR
            -9976.392f, -7592.601f, 2.061f, 1.5f, 4.2f, -9977.221f, -7594.231f, 2.061f, 1f, -0f, 0f,   // Westinghouse Boulevard RXR
            -9978.208f, -7596.004f, 2.061f, 1.5f, 4.2f, -9979.036f, -7597.635f, 2.061f, 1f, -0f, 0f,   // Westinghouse Boulevard RXR
            11879.27f, 3408.919f, -2.9874f, 1.679f, 0.3f, 11881.04f, 3408.39f, -2.9874f, 1f, 0.007f, 0f,   // Harrisburg Road stop line
            11883.88f, 3438.562f, -2.9874f, 1.5f, 4.2f, 11885.65f, 3438.034f, -2.9874f, 1f, 0.006f, 0f,   // Harrisburg Road RXR
            11880.89f, 3393.579f, 0.1542f, 1.679f, 0.3f, 11882.66f, 3393.051f, 0.1542f, 1f, 0.004f, 0f,   // Harrisburg Road stop line
            11876.28f, 3363.935f, 0.1542f, 1.5f, 4.2f, 11878.05f, 3363.406f, 0.1542f, 1f, 0.002f, 0f,   // Harrisburg Road RXR
            -11030.69f, 10664.12f, 2.2362f, 3.508f, 0.3f, -11030.01f, 10664.98f, 2.2362f, 0.6893f, 0f, 0f,   // Freedom Drive stop line
            -11024.79f, 10669.62f, 1.834f, 1.679f, 0.3f, float.NaN, 0f, 0f, 1f, 0f, 0f,   // Mount Holly Road
            -277.277f, 8357.901f, -2.5336f, 4.422f, 0.3f, -273.371f, 8360.312f, -2.5336f, 1f, -0.038f, 0f,   // North Graham Street stop line
            -257.455f, 8380.667f, -2.5284f, 1.274f, 4.2f, -253.537f, 8383.057f, -2.5284f, 1f, -0.03f, 0f,   // North Graham Street RXR
            -260.03f, 8382.479f, -2.5284f, 1.274f, 4.2f, -256.112f, 8384.868f, -2.5284f, 1f, -0.03f, 0f,   // North Graham Street RXR
            -262.604f, 8384.29f, -2.5284f, 1.274f, 4.2f, -258.686f, 8386.68f, -2.5284f, 1f, -0.03f, 0f,   // North Graham Street RXR
            -287.829f, 8325.003f, 0.5748f, 4.422f, 0.3f, -284.006f, 8327.541f, 0.5748f, 1f, -0.03f, 0f,   // North Graham Street stop line
            -306.777f, 8301.533f, 0.5745f, 1.274f, 4.2f, -302.954f, 8304.072f, 0.5745f, 1f, -0.017f, 0f,   // North Graham Street RXR
            -304.134f, 8299.822f, 0.5745f, 1.274f, 4.2f, -300.312f, 8302.362f, 0.5745f, 1f, -0.017f, 0f,   // North Graham Street RXR
            -301.492f, 8298.111f, 0.5745f, 1.274f, 4.2f, -297.669f, 8300.651f, 0.5745f, 1f, -0.017f, 0f,   // North Graham Street RXR
            -15408.35f, 19088.02f, 1.9697f, 2.593f, 0.3f, -15405.53f, 19088.81f, 1.9697f, 1f, 0.091f, 0f,   // Lucia Riverbend Highway stop line
            -15435.4f, 19101.11f, 1.9777f, 1.147f, 4.2f, -15432.57f, 19101.88f, 1.9777f, 1f, 0.083f, 0f,   // Lucia Riverbend Highway RXR
            -15436.55f, 19098.45f, 1.9777f, 1.147f, 4.2f, -15433.72f, 19099.22f, 1.9777f, 1f, 0.083f, 0f,   // Lucia Riverbend Highway RXR
            -15373.01f, 19079.5f, -1.1791f, 2.593f, 0.3f, -15370.19f, 19080.31f, -1.1791f, 1f, 0.023f, 0f,   // Lucia Riverbend Highway stop line
            -15345.66f, 19067.27f, -1.2081f, 1.147f, 4.2f, -15342.9f, 19068.2f, -1.2212f, 1f, -0.028f, 0f,   // Lucia Riverbend Highway RXR
            -15344.63f, 19069.98f, -1.2081f, 1.147f, 4.2f, -15341.91f, 19070.91f, -1.2212f, 1f, -0.028f, 0f,   // Lucia Riverbend Highway RXR
            -7133.062f, 10136.78f, 0.5079f, 1.679f, 0.3f, -7131.75f, 10135.38f, 0.5079f, 1f, -0.012f, 0f,   // Hovis Road stop line
            -7147.612f, 10110.57f, 0.5008f, 1.5f, 4.2f, -7146.289f, 10109.17f, 0.5008f, 1f, -0.018f, 0f,   // Hovis Road RXR
            -1905.963f, 4703.795f, -0.7702f, 5.486f, 0.3f, -1904.565f, 4704.98f, -0.7702f, 1f, -0.001f, 0f,   // East 6th Street stop line
            -1887.842f, 4679.577f, -0.7702f, 1.5f, 4.2f, -1886.444f, 4680.762f, -0.7702f, 1f, -0f, 0f,   // East 6th Street RXR
            -1885.073f, 4682.263f, -0.7702f, 1.5f, 4.2f, -1883.675f, 4683.448f, -0.7702f, 1f, -0f, 0f,   // East 6th Street RXR
            -1882.305f, 4684.949f, -0.7702f, 1.5f, 4.2f, -1880.907f, 4686.134f, -0.7702f, 1f, -0f, 0f,   // East 6th Street RXR
            -6056.042f, 8983.3f, 0.927f, 3.508f, 0.3f, -6055.339f, 8982.285f, 0.927f, 0.9434f, -0f, 0f,   // South Hoskins Road stop line
            -6081.179f, 8966.815f, 0.927f, 1.5f, 4.2f, -6082.219f, 8968.123f, 0.927f, 0.6027f, -0.002f, 0f,   // South Hoskins Road RXR
            -6078.894f, 8963.77f, 0.927f, 1.5f, 4.2f, -6080.774f, 8966.196f, 0.927f, 0.6027f, -0.002f, 0f,   // South Hoskins Road RXR
            -6399.683f, 9518.023f, 2.5267f, 2.593f, 0.3f, -6401.055f, 9523.136f, 2.5267f, 1f, 0.06f, 0f,   // Rozzelles Ferry Road stop line
            -6415.808f, 9543.362f, 2.5267f, 1.147f, 4.2f, -6417.18f, 9548.476f, 2.5267f, 1f, 0.085f, 0f,   // Rozzelles Ferry Road RXR
            -6418.171f, 9541.693f, 2.5267f, 1.147f, 4.2f, -6419.543f, 9546.807f, 2.5267f, 1f, 0.085f, 0f,   // Rozzelles Ferry Road RXR
            -6373.186f, 9490.535f, -0.6149f, 2.593f, 0.3f, -6374.558f, 9495.647f, -0.6149f, 1f, 0.033f, 0f,   // Rozzelles Ferry Road stop line
            -6357.061f, 9465.196f, -0.6149f, 1.147f, 4.2f, -6358.433f, 9470.309f, -0.6149f, 1f, -0.04f, 0f,   // Rozzelles Ferry Road RXR
            -6354.698f, 9466.865f, -0.6149f, 1.147f, 4.2f, -6356.069f, 9471.978f, -0.6149f, 1f, -0.04f, 0f,   // Rozzelles Ferry Road RXR
            -6103.19f, 9780.962f, -0.6091f, 1.5f, 4.2f, -6105.614f, 9779.354f, -0.6091f, 1f, 0.001f, 0f,   // Brookshire Boulevard RXR
            -6098.837f, 9783.999f, -0.6091f, 1.5f, 4.2f, -6101.261f, 9782.391f, -0.6091f, 1f, 0.001f, 0f,   // Brookshire Boulevard RXR
            -5021.628f, 10108.04f, -2.5175f, 1.679f, 0.3f, -5020.095f, 10107.04f, -2.5175f, 1f, 0.001f, 0f,   // North Hoskins Road stop line
            -5002.618f, 10131.52f, -2.4028f, 1.5f, 4.2f, -5001.209f, 10130.35f, -2.4028f, 1f, 0.002f, 0f,   // North Hoskins Road RXR
            -5026.173f, 10094.45f, 0.5828f, 1.679f, 0.3f, -5024.601f, 10093.52f, 0.5828f, 1f, 0.001f, 0f,   // North Hoskins Road stop line
            -5041.129f, 10068.69f, 0.4832f, 1.5f, 4.2f, -5039.471f, 10067.91f, 0.4832f, 1f, 0.001f, 0f,   // North Hoskins Road RXR
            -2018.185f, 4633.415f, 2.3246f, 7.315f, 0.3f, -2020.992f, 4631.033f, 2.3246f, 1f, 0.006f, 0f,   // East 5th Street stop line
            -2036.891f, 4657.553f, 2.2935f, 1.5f, 4.2f, -2039.623f, 4655.085f, 2.2935f, 1f, 0.01f, 0f,   // East 5th Street RXR
            -2039.41f, 4654.697f, 2.2935f, 1.5f, 4.2f, -2042.141f, 4652.229f, 2.2935f, 1f, 0.01f, 0f,   // East 5th Street RXR
            -2041.928f, 4651.841f, 2.2935f, 1.5f, 4.2f, -2044.659f, 4649.373f, 2.2935f, 1f, 0.01f, 0f,   // East 5th Street RXR
            -2044.446f, 4648.985f, 2.2935f, 1.5f, 4.2f, -2047.178f, 4646.518f, 2.2935f, 1f, 0.01f, 0f,   // East 5th Street RXR
            -223.209f, 8518.946f, 2.1715f, 1.5f, 4.2f, -223.51f, 8518.568f, 2.1715f, 0.8896f, -0f, 0f,   // Atando Avenue RXR
            -225.361f, 8515.805f, 2.1715f, 1.5f, 4.2f, -225.358f, 8515.871f, 2.1715f, 0.8896f, -0f, 0f,   // Atando Avenue RXR
        };
    }
}
