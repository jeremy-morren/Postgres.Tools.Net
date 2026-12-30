#!/bin/bash
# Merges the code coverage of all test runs into a report, with ReportGenerator
# usage: coverage-report.sh <directory with the results> <output directory>
set -euo pipefail

results=$1 output=$2
cd "$(dirname "$0")/.."
root=$(pwd -W 2>/dev/null || pwd) # Windows path in Git Bash

# The paths of the source files are different on each operating system. If they weren't the same, each would be counted separately
find "$results" -name '*.cobertura.xml' -exec sed -i -E \
    -e ':slash; s#(filename="[^"]*)\\#\1/#; t slash' \
    -e "s#filename=\"[^\"]*/(src/Postgres\.Tools\.Net/)#filename=\"$root/\1#g" {} +

dotnet tool exec --yes dotnet-reportgenerator-globaltool@5.6.5 -- \
    "-reports:$results/**/*.cobertura.xml" \
    "-targetdir:$output" \
    "-reporttypes:MarkdownSummaryGithub;TextSummary;Html_Dark" \
    "-assemblyfilters:+Postgres.Tools.Net" \
    "-title:Code coverage"
