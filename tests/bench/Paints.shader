Shader "Bench/Paints" {
  Properties { _Color ("Color", Color) = (1,1,1,1) _ACIMap ("Second picture", 2D) = "white" {} }
  SubShader { Pass { Color [_Color] } }
}
