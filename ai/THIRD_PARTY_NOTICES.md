# AlphaCube

Source: https://github.com/kyo-takano/alphacube

Package version: 0.1.6. Source inspected at commit `d549835d62f56cf7816b0f02a3281fd6f7ff686f`.

Checkpoint: `small.zip`, downloaded from the author's GitHub release. Its URL, size, and published SHA-256 are recorded in `model-manifest.json`. The checkpoint is cached locally and is not committed to this repository.

AlphaCube uses a pretrained neural network and beam search. Research background: Kyo Takano, *Self-Supervision is All You Need for Solving Rubik's Cube*, Transactions on Machine Learning Research, 2023, https://openreview.net/forum?id=bnBeNFB27b.

The 4×4/5×5 geometric simulator and constructive reduction code in `nxn_cube.py` and `reduction.py` are implemented in this project. They use commutators generated from the simulator, not an external NxN solver or downloaded lookup tables. Background on reduction and parity: Jaap Scherphuis, *Rubik's Revenge*, https://www.jaapsch.net/puzzles/cube4.htm.

## MIT License

Copyright (c) 2023 Kyo Takano

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
