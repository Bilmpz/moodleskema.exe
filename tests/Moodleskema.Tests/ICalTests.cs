using Moodleskema.Core;
using static Moodleskema.Tests.Fixtures;

namespace Moodleskema.Tests;

public class ICalTests
{
    [Fact]
    public void Reads_a_moodle_lesson_in_utc_as_danish_time()
    {
        var text = Calendar(Event(
            "UID:12345@moodle.aau.dk",
            "SUMMARY:OOP forelæsning",
            "DESCRIPTION:Kapitel 7",
            "CLASS:PUBLIC",
            "LAST-MODIFIED:20261201T120000Z",
            "DTSTAMP:20261213T120000Z",
            "DTSTART:20261214T091500Z",
            "DTEND:20261214T110000Z",
            "LOCATION:0.2.13",
            "CATEGORIES:OOP"));

        var item = Assert.Single(ICal.Parse(text, Cph));

        Assert.Equal("12345@moodle.aau.dk", item.Uid);
        Assert.Equal("OOP forelæsning", item.Title);
        Assert.Equal(EventKind.Lesson, item.Kind);
        Assert.Equal(At("2026-12-14 10:15"), item.Start);
        Assert.Equal("10:15–12:00", Format.Range(item.Start, item.End, Cph));
        Assert.Equal("0.2.13", item.Location);
        Assert.Equal("OOP", item.Course);
        Assert.Equal("Kapitel 7", item.Description);
    }

    [Fact]
    public void Unfolds_lines_and_unescapes_text_and_finds_the_room_in_the_description()
    {
        var text = Calendar(Event(
            "UID:1",
            "SUMMARY:Forelæsning 5\\, objekter og",
            "  klasser",
            "DESCRIPTION:Husk bogen\\nLokale: 1.1.01\\nUnderviser: K",
            "DTSTART:20261214T091500Z",
            "DTEND:20261214T110000Z",
            "CATEGORIES:OOP\\, E26,Andet"));

        var item = Assert.Single(ICal.Parse(text, Cph));

        Assert.Equal("Forelæsning 5, objekter og klasser", item.Title);
        Assert.Equal("1.1.01", item.Location);
        Assert.Equal("OOP, E26", item.Course);
        Assert.Equal("Husk bogen\nLokale: 1.1.01\nUnderviser: K", item.Description);
    }

    [Fact]
    public void Reads_tzid_floating_times_and_summer_time()
    {
        var text = Calendar(
            Event("UID:a", "SUMMARY:Med TZID", "DTSTART;TZID=Europe/Copenhagen:20261214T081500", "DTEND;TZID=\"Europe/Copenhagen\":20261214T100000"),
            Event("UID:b", "SUMMARY:Uden zone", "DTSTART:20261214T120000", "DTEND:20261214T134500"),
            Event("UID:c", "SUMMARY:Sommer", "DTSTART:20260615T071500Z", "DTEND:20260615T090000Z"));

        var events = ICal.Parse(text, Cph).ToDictionary(e => e.Uid);

        Assert.Equal(At("2026-12-14 08:15"), events["a"].Start);
        Assert.Equal(At("2026-12-14 10:00"), events["a"].End);
        Assert.Equal(At("2026-12-14 12:00"), events["b"].Start);
        Assert.Equal("09:15–11:00", Format.Range(events["c"].Start, events["c"].End, Cph));
    }

    [Fact]
    public void A_zero_length_event_is_a_deadline()
    {
        var text = Calendar(
            Event("UID:due1", "SUMMARY:Aflevering 3 skal afleveres", "DTSTART:20261214T225900Z", "DTEND:20261214T225900Z", "CATEGORIES:OOP"),
            Event("UID:due2", "SUMMARY:Quiz lukker", "DTSTART:20261216T110000Z"));

        var events = ICal.Parse(text, Cph);

        Assert.All(events, e => Assert.Equal(EventKind.Deadline, e.Kind));
        Assert.Equal("23:59", Format.Clock(events[0].Start, Cph));
        Assert.Equal(events[1].Start, events[1].End);
    }

    [Fact]
    public void Reads_whole_days_and_durations()
    {
        var text = Calendar(
            Event("UID:day", "SUMMARY:Studiestart", "DTSTART;VALUE=DATE:20261218", "DTEND;VALUE=DATE:20261219"),
            Event("UID:dur", "SUMMARY:Øvelser", "DTSTART:20261214T113000Z", "DURATION:PT1H45M"));

        var events = ICal.Parse(text, Cph).ToDictionary(e => e.Uid);

        Assert.Equal(EventKind.AllDay, events["day"].Kind);
        Assert.Equal(At("2026-12-18 00:00"), events["day"].Start);
        Assert.Equal(At("2026-12-19 00:00"), events["day"].End);
        Assert.Equal(EventKind.Lesson, events["dur"].Kind);
        Assert.Equal("12:30–14:15", Format.Range(events["dur"].Start, events["dur"].End, Cph));
    }

    [Fact]
    public void Skips_cancelled_events_and_events_without_a_start_and_makes_up_a_missing_uid()
    {
        var text = Calendar(
            Event("UID:x", "SUMMARY:Aflyst", "STATUS:CANCELLED", "DTSTART:20261214T091500Z", "DTEND:20261214T110000Z"),
            Event("UID:y", "SUMMARY:Uden start"),
            Event("SUMMARY:Uden UID", "DTSTART:20261214T091500Z", "DTEND:20261214T110000Z"));

        var item = Assert.Single(ICal.Parse(text, Cph));

        Assert.Equal("Uden UID", item.Title);
        Assert.StartsWith("Uden UID|", item.Uid);
    }

    [Theory]
    [InlineData("BEGIN:VCALENDAR\r\nEND:VCALENDAR", true)]
    [InlineData("﻿\r\nBEGIN:VCALENDAR\nEND:VCALENDAR", true)]
    [InlineData("<!DOCTYPE html><html><title>Log ind</title></html>", false)]
    [InlineData("", false)]
    public void Recognises_a_calendar(string text, bool expected)
    {
        Assert.Equal(expected, ICal.LooksLikeCalendar(text));
    }

    [Theory]
    [InlineData("PT1H45M", 105.0)]
    [InlineData("P1D", 1440.0)]
    [InlineData("P1W", 10080.0)]
    [InlineData("-PT15M", -15.0)]
    [InlineData("PT90S", 1.5)]
    public void Reads_durations(string text, double minutes)
    {
        Assert.Equal(TimeSpan.FromMinutes(minutes), ICal.ParseDuration(text));
    }
}
