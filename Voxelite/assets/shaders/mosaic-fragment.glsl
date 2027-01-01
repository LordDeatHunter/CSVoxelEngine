#version 460 core

// A tile of the loading picture: its piece of the picture, brightened a little while it flashes.
in vec2 vPicture;
flat in float vFlash;

uniform sampler2D uPicture;

out vec4 FragColor;

void main()
{
    FragColor = vec4(texture(uPicture, vPicture).rgb + vFlash, 1.0);
}
