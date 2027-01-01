namespace RoundLab.Desktop.Controls.Pov;

internal static class PovShaders
{
    public const string VertexEs = """
        #version 300 es
        precision highp float;
        layout(location = 0) in vec3 aPos;
        layout(location = 1) in vec3 aNormal;
        layout(location = 2) in vec3 aColor;
        layout(location = 3) in vec2 aUv;
        uniform mat4 uMvp;
        uniform mat4 uModel;
        out vec3 vNormal;
        out vec3 vColor;
        out vec2 vUv;
        void main() {
            vNormal = mat3(uModel) * aNormal;
            vColor = aColor;
            vUv = aUv;
            gl_Position = uMvp * vec4(aPos, 1.0);
        }
        """;

    public const string FragmentEs = """
        #version 300 es
        precision highp float;
        in vec3 vNormal;
        in vec3 vColor;
        in vec2 vUv;
        uniform vec3 uLightDir;
        uniform sampler2D uTex;
        uniform float uUseTex;
        out vec4 FragColor;
        void main() {
            vec3 n = normalize(vNormal);
            float ndl = max(dot(n, normalize(uLightDir)), 0.0);
            float light = 0.44 + 0.40 * ndl + 0.16 * (0.5 + 0.5 * n.z);
            vec3 base = vColor;
            if (uUseTex > 0.5) {
                vec4 tex = texture(uTex, vUv);
                base = mix(vColor, tex.rgb, 0.92);
            }
            float haze = 1.0 - exp(-0.00024 / gl_FragCoord.w);
            FragColor = vec4(mix(base * light, vec3(0.61, 0.70, 0.77), haze), 1.0);
        }
        """;

    public const string VertexGl = """
        #version 330 core
        layout(location = 0) in vec3 aPos;
        layout(location = 1) in vec3 aNormal;
        layout(location = 2) in vec3 aColor;
        layout(location = 3) in vec2 aUv;
        uniform mat4 uMvp;
        uniform mat4 uModel;
        out vec3 vNormal;
        out vec3 vColor;
        out vec2 vUv;
        void main() {
            vNormal = mat3(uModel) * aNormal;
            vColor = aColor;
            vUv = aUv;
            gl_Position = uMvp * vec4(aPos, 1.0);
        }
        """;

    public const string FragmentGl = """
        #version 330 core
        in vec3 vNormal;
        in vec3 vColor;
        in vec2 vUv;
        uniform vec3 uLightDir;
        uniform sampler2D uTex;
        uniform float uUseTex;
        out vec4 FragColor;
        void main() {
            vec3 n = normalize(vNormal);
            float ndl = max(dot(n, normalize(uLightDir)), 0.0);
            float light = 0.44 + 0.40 * ndl + 0.16 * (0.5 + 0.5 * n.z);
            vec3 base = vColor;
            if (uUseTex > 0.5) {
                vec4 tex = texture(uTex, vUv);
                base = mix(vColor, tex.rgb, 0.92);
            }
            float haze = 1.0 - exp(-0.00024 / gl_FragCoord.w);
            FragColor = vec4(mix(base * light, vec3(0.61, 0.70, 0.77), haze), 1.0);
        }
        """;
}
